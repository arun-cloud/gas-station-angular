using GasStation.Application.Common;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Application.Treasury;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Purchasing;

/// <summary>
/// Supplier payments: one payment from one branch, split over one or more of the supplier's bills in any branch. Cash
/// leaves the paying branch's safe, anything else its bank account. Each other branch whose bill was paid now owes the
/// paying branch its share, booked as an approved bill payment transfer.
/// </summary>
public sealed class SupplierPaymentService(
    IAppDbContext db, IBranchAccessService access, IUserDirectory users, ISupplierService suppliers, TimeProvider clock) : ISupplierPaymentService
{
    private const string PaymentCategory = "PAYMENT_METHOD";
    private const int MaxNumberAttempts = 5;

    public async Task<SupplierPaymentDetailDto> PayAsync(PaySupplierRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == r.SupplierId, ct)
            ?? throw new NotFoundException("Supplier", r.SupplierId);

        var method = r.Method.Trim().ToUpperInvariant();
        var known = await db.ReferenceDataValues.AsNoTracking()
            .AnyAsync(v => v.IsActive && v.Category!.Code == PaymentCategory && v.Code == method, ct);
        if (!known) throw new BusinessRuleException($"Payment method '{method}' is not in the payment methods list.");
        var isCash = method == PaymentMethods.Cash;
        BankAccount? account = null;
        if (!isCash)
        {
            if (r.BankAccountId is not { } accId) throw new BusinessRuleException("Choose the bank account the money left.");
            account = await Ledgers.RequireAccountAsync(db, accId, r.BranchId, ct);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var at = r.PaidAt?.ToUniversalTime() ?? now;
        if (at > now.AddMinutes(5)) throw new BusinessRuleException("A payment cannot be dated in the future.");

        for (var attempt = 1; ; attempt++)
        {
            var ids = r.Allocations.Select(a => a.InvoiceId).ToList();
            var bills = await db.SupplierInvoices.Include(i => i.Supplier).Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
            var visible = await access.GetAccessibleBranchIdsAsync(ct);
            var parts = new List<(SupplierInvoice Bill, decimal Amount)>();
            foreach (var a in r.Allocations)
            {
                var bill = bills.GetValueOrDefault(a.InvoiceId) ?? throw new NotFoundException("Supplier invoice", a.InvoiceId);
                if (visible is not null && !visible.Contains(bill.BranchId)) throw new ForbiddenException("One of the bills belongs to a branch you cannot see.");
                if (bill.SupplierId != supplier.Id) throw new BusinessRuleException($"Bill {bill.InvoiceNumber} is from another supplier.");
                if (bill.Status is SupplierInvoiceStatus.Paid or SupplierInvoiceStatus.Cancelled)
                    throw new BusinessRuleException($"Bill {bill.InvoiceNumber} is already settled.");
                var amount = Vat.Money(a.Amount);
                var left = bill.Total - bill.PaidAmount;
                if (amount > left) throw new BusinessRuleException($"Bill {bill.InvoiceNumber} has {left:0.00} left to pay; its part cannot be larger.");
                parts.Add((bill, amount));
            }
            var total = parts.Sum(p => p.Amount);

            var payment = new SupplierPayment
            {
                BranchId = r.BranchId, SupplierId = supplier.Id, PaidAt = at, Amount = total, Method = method, BankAccountId = account?.Id,
                Reference = string.IsNullOrWhiteSpace(r.Reference) ? null : r.Reference.Trim(),
                Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(),
                Allocations = parts.Select(p => new SupplierPaymentAllocation { SupplierInvoiceId = p.Bill.Id, Amount = p.Amount }).ToList(),
            };
            // Added through the set: the client-generated key would otherwise make EF treat it as an existing row.
            db.SupplierPayments.Add(payment);
            foreach (var (bill, amount) in parts)
            {
                bill.PaidAmount += amount;
                bill.Status = bill.PaidAmount >= bill.Total ? SupplierInvoiceStatus.Paid : SupplierInvoiceStatus.PartiallyPaid;
            }

            var label = parts.Count == 1 ? parts[0].Bill.InvoiceNumber : string.Join(", ", parts.Select(p => p.Bill.InvoiceNumber));
            if (isCash)
            {
                var safe = await Ledgers.SafeBalanceAsync(db, r.BranchId, ct);
                if (total > safe) throw new BusinessRuleException($"The safe holds {safe:0.00}; pay the rest by another method.");
                db.CashMovements.Add(new CashMovement
                {
                    BranchId = r.BranchId, Kind = CashMovementKind.SupplierPayment, Amount = -total, OccurredAt = at,
                    Reference = Clip(payment.Reference ?? label, 50), Note = Clip($"{supplier.Name}: {label}", 300),
                });
            }
            else
            {
                db.BankEntries.Add(new BankEntry
                {
                    BranchId = r.BranchId, BankAccountId = account!.Id, Kind = BankEntryKind.SupplierPayment, Amount = -total, OccurredAt = at,
                    Reference = Clip(payment.Reference ?? label, 50), Note = Clip($"{supplier.Name}: {label}", 300), SupplierPaymentId = payment.Id,
                });
            }

            // Bills of other branches: that branch now owes the paying branch. Booked at once; the payment already happened.
            var number = await Ledgers.NextTransferNumberAsync(db, now, ct);
            var seq = int.Parse(number[(number.LastIndexOf('-') + 1)..]);
            foreach (var g in parts.Where(p => p.Bill.BranchId != r.BranchId).GroupBy(p => p.Bill.BranchId))
            {
                db.BranchTransfers.Add(new BranchTransfer
                {
                    Number = $"TR-{now.Year}-{seq++:00000}", Kind = BranchTransferKind.BillPayment, Status = BranchTransferStatus.Approved,
                    FromBranchId = r.BranchId, ToBranchId = g.Key, Amount = g.Sum(p => p.Amount), OccurredAt = at, SupplierPaymentId = payment.Id,
                    Reference = Clip(string.Join(", ", g.Select(p => p.Bill.InvoiceNumber)), 50), Note = Clip($"Paid {supplier.Name} for this branch", 300),
                    DecidedAt = now,
                });
            }

            try
            {
                await db.SaveChangesAsync(ct);
                return await GetAsync(payment.Id, ct);
            }
            catch (DbUpdateException) when (attempt < MaxNumberAttempts)
            {
                // A transfer number was taken at the same moment; start again from fresh bill balances.
                db.DiscardChanges();
            }
        }
    }

    public async Task<SupplierPaymentDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var p = await Payments().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Supplier payment", id);
        await access.EnsureAccessAsync(p.BranchId, ct);
        return (await MapAsync([p], ct))[0];
    }

    public async Task<SupplierStatementDto> StatementAsync(Guid supplierId, CancellationToken ct = default)
    {
        var supplier = await suppliers.GetAsync(supplierId, ct);
        var visible = await access.GetAccessibleBranchIdsAsync(ct);
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var today = BusinessDay.Of(clock.GetUtcNow().UtcDateTime, settings.TimeZone, settings.BusinessDayCutoff);

        var open = await db.SupplierInvoices.AsNoTracking()
            .Where(i => i.SupplierId == supplierId && (i.Status == SupplierInvoiceStatus.Unpaid || i.Status == SupplierInvoiceStatus.PartiallyPaid)
                && (visible == null || visible.Contains(i.BranchId)))
            .OrderBy(i => i.DueDate).ThenBy(i => i.InvoiceDate).ToListAsync(ct);
        var branchIds = open.Select(i => i.BranchId).Distinct().ToList();
        var branches = await db.Branches.AsNoTracking().Where(b => branchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);

        var bills = open.Select(i =>
        {
            var b = branches[i.BranchId];
            return new OpenBillDto(i.Id, b.Id, b.Code, b.Name, b.NameAr, i.InvoiceNumber, i.InvoiceDate, i.DueDate, i.Total, i.PaidAmount,
                i.Total - i.PaidAmount, i.DueDate < today);
        }).ToList();
        var byBranch = bills.GroupBy(i => i.BranchId).Select(g =>
        {
            var b = branches[g.Key];
            return new SupplierBranchBalanceDto(b.Id, b.Code, b.Name, b.NameAr, g.Sum(x => x.Balance), g.Where(x => x.IsOverdue).Sum(x => x.Balance), g.Count());
        }).OrderByDescending(x => x.Outstanding).ToList();

        var recent = await Payments().Where(p => p.SupplierId == supplierId && (visible == null || visible.Contains(p.BranchId)))
            .OrderByDescending(p => p.PaidAt).Take(50).ToListAsync(ct);
        return new SupplierStatementDto(supplier, byBranch, bills, await MapAsync(recent, ct));
    }

    private IQueryable<SupplierPayment> Payments() => db.SupplierPayments.AsNoTracking().Include(p => p.Supplier).Include(p => p.BankAccount)
        .Include(p => p.Allocations).ThenInclude(a => a.SupplierInvoice);

    private async Task<IReadOnlyList<SupplierPaymentDetailDto>> MapAsync(IReadOnlyList<SupplierPayment> list, CancellationToken ct)
    {
        var branchIds = list.Select(p => p.BranchId).Concat(list.SelectMany(p => p.Allocations).Select(a => a.SupplierInvoice!.BranchId)).Distinct().ToList();
        var codes = await db.Branches.AsNoTracking().Where(b => branchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Code, ct);
        var ids = list.Select(p => p.Id).ToList();
        var transfers = (await db.BranchTransfers.AsNoTracking().Where(t => t.SupplierPaymentId != null && ids.Contains(t.SupplierPaymentId.Value))
            .Select(t => new { t.SupplierPaymentId, t.Number }).ToListAsync(ct)).ToLookup(t => t.SupplierPaymentId!.Value, t => t.Number);
        var names = await users.GetNamesAsync(list.Where(p => p.CreatedBy is not null).Select(p => p.CreatedBy!.Value), ct);
        return list.Select(p => new SupplierPaymentDetailDto(
            p.Id, p.BranchId, codes.GetValueOrDefault(p.BranchId, "—"), p.SupplierId, p.Supplier!.Name, p.PaidAt, p.Amount, p.Method,
            p.BankAccount is { } acc ? $"{acc.BankName} · {acc.AccountName}" : null, p.Reference, p.Note,
            p.CreatedBy is { } by ? names.GetValueOrDefault(by, "—") : "—",
            p.Allocations.OrderBy(a => a.SupplierInvoice!.InvoiceNumber).Select(a => new PaymentAllocationDto(
                a.SupplierInvoiceId, a.SupplierInvoice!.InvoiceNumber, a.SupplierInvoice.BranchId, codes.GetValueOrDefault(a.SupplierInvoice.BranchId, "—"), a.Amount)).ToList(),
            transfers[p.Id].OrderBy(n => n).ToList())).ToList();
    }

    private static string Clip(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}
