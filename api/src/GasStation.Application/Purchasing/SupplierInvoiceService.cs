using GasStation.Application.Common;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Purchasing;

/// <summary>Accounts payable: supplier bills per branch, and the payments that settle them.</summary>
public sealed class SupplierInvoiceService(IAppDbContext db, IBranchAccessService access, IUserDirectory users, TimeProvider clock)
    : ISupplierInvoiceService
{
    private const string PaymentCategory = "PAYMENT_METHOD";

    public async Task<PayablesDto> ListAsync(SupplierInvoiceQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var today = await TodayAsync(ct);

        var open = await db.SupplierInvoices.AsNoTracking()
            .Where(i => i.BranchId == q.BranchId && (i.Status == SupplierInvoiceStatus.Unpaid || i.Status == SupplierInvoiceStatus.PartiallyPaid))
            .Select(i => new { i.Total, i.PaidAmount, i.DueDate }).ToListAsync(ct);
        var outstanding = open.Sum(i => i.Total - i.PaidAmount);
        var overdue = open.Where(i => i.DueDate < today).Sum(i => i.Total - i.PaidAmount);
        var dueSoon = open.Where(i => i.DueDate >= today && i.DueDate <= today.AddDays(7)).Sum(i => i.Total - i.PaidAmount);

        var query = db.SupplierInvoices.AsNoTracking().Where(i => i.BranchId == q.BranchId);
        if (q.SupplierId is { } sid) query = query.Where(i => i.SupplierId == sid);
        if (q.Status is { } st) query = query.Where(i => i.Status == st);
        if (q.Open == true)
            query = query.Where(i => i.Status == SupplierInvoiceStatus.Unpaid || i.Status == SupplierInvoiceStatus.PartiallyPaid);
        if (q.Overdue == true)
            query = query.Where(i => (i.Status == SupplierInvoiceStatus.Unpaid || i.Status == SupplierInvoiceStatus.PartiallyPaid) && i.DueDate < today);
        if (!string.IsNullOrWhiteSpace(q.Search)) query = query.Where(i => i.InvoiceNumber.Contains(q.Search.Trim()));
        var total = await query.CountAsync(ct);
        var page = await Includes(query).OrderBy(i => i.Status == SupplierInvoiceStatus.Paid || i.Status == SupplierInvoiceStatus.Cancelled)
            .ThenBy(i => i.DueDate).ThenByDescending(i => i.InvoiceDate)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var names = await NamesAsync(page, ct);
        return new PayablesDto(outstanding, overdue, dueSoon,
            new PagedResult<SupplierInvoiceDto>(page.Select(i => Map(i, today, names)).ToList(), q.SafePage, q.SafePageSize, total));
    }

    public async Task<SupplierInvoiceDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var i = await Includes(db.SupplierInvoices.AsNoTracking()).FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Supplier invoice", id);
        await access.EnsureAccessAsync(i.BranchId, ct);
        return Map(i, await TodayAsync(ct), await NamesAsync([i], ct));
    }

    public async Task<SupplierInvoiceDto> CreateAsync(CreateSupplierInvoiceRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == r.SupplierId, ct)
            ?? throw new NotFoundException("Supplier", r.SupplierId);
        var number = r.InvoiceNumber.Trim();
        if (await db.SupplierInvoices.AnyAsync(i => i.SupplierId == supplier.Id && i.InvoiceNumber == number, ct))
            throw new ConflictException($"Invoice {number} from {supplier.Name} is already recorded.");
        if (r.PurchaseOrderId is { } poId)
        {
            var po = await db.PurchaseOrders.AsNoTracking().FirstOrDefaultAsync(p => p.Id == poId, ct)
                ?? throw new NotFoundException("Purchase order", poId);
            if (po.BranchId != r.BranchId || po.SupplierId != supplier.Id)
                throw new BusinessRuleException("The purchase order belongs to another branch or supplier.");
            if (po.Status == PurchaseOrderStatus.Cancelled) throw new BusinessRuleException("The purchase order is cancelled.");
        }
        var today = await TodayAsync(ct);
        if (r.InvoiceDate > today) throw new BusinessRuleException("The invoice date cannot be in the future.");

        var net = Vat.Money(r.NetAmount);
        var vat = Vat.Money(r.VatAmount);
        var inv = new SupplierInvoice
        {
            BranchId = r.BranchId, SupplierId = supplier.Id, PurchaseOrderId = r.PurchaseOrderId, InvoiceNumber = number,
            InvoiceDate = r.InvoiceDate, DueDate = r.DueDate ?? r.InvoiceDate.AddDays(supplier.PaymentTermsDays),
            NetAmount = net, VatAmount = vat, Total = net + vat, Status = SupplierInvoiceStatus.Unpaid,
            Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim(),
        };
        db.SupplierInvoices.Add(inv);
        await db.SaveChangesAsync(ct);
        return await GetAsync(inv.Id, ct);
    }

    public async Task<SupplierInvoiceDto> PayAsync(Guid id, PaySupplierInvoiceRequest r, CancellationToken ct = default)
    {
        var inv = await db.SupplierInvoices.Include(i => i.Supplier).FirstOrDefaultAsync(i => i.Id == id, ct)
            ?? throw new NotFoundException("Supplier invoice", id);
        await access.EnsureAccessAsync(inv.BranchId, ct);
        if (inv.Status is SupplierInvoiceStatus.Paid or SupplierInvoiceStatus.Cancelled)
            throw new BusinessRuleException("This invoice is already settled.");
        var amount = Vat.Money(r.Amount);
        var balance = inv.Total - inv.PaidAmount;
        if (amount > balance) throw new BusinessRuleException($"The invoice has {balance:0.00} left to pay; a payment cannot be larger.");

        var method = r.Method.Trim().ToUpperInvariant();
        var known = await db.ReferenceDataValues.AsNoTracking()
            .AnyAsync(v => v.IsActive && v.Category!.Code == PaymentCategory && v.Code == method, ct);
        if (!known) throw new BusinessRuleException($"Payment method '{method}' is not in the payment methods list.");

        var now = clock.GetUtcNow().UtcDateTime;
        var at = r.PaidAt?.ToUniversalTime() ?? now;
        if (at > now.AddMinutes(5)) throw new BusinessRuleException("A payment cannot be dated in the future.");

        if (method == PaymentMethods.Cash)
        {
            var safe = (await db.CashMovements.AsNoTracking().Where(m => m.BranchId == inv.BranchId).Select(m => m.Amount).ToListAsync(ct)).Sum();
            if (amount > safe) throw new BusinessRuleException($"The safe holds {safe:0.00}; pay the rest by another method.");
            db.CashMovements.Add(new CashMovement
            {
                BranchId = inv.BranchId, Kind = CashMovementKind.SupplierPayment, Amount = -amount, OccurredAt = at,
                Reference = inv.InvoiceNumber, Note = inv.Supplier!.Name,
            });
        }

        // Added through the set: the client-generated key would otherwise make EF treat it as an existing row.
        db.SupplierPayments.Add(new SupplierPayment
        {
            SupplierInvoiceId = inv.Id, BranchId = inv.BranchId, SupplierId = inv.SupplierId, PaidAt = at, Amount = amount, Method = method,
            Reference = string.IsNullOrWhiteSpace(r.Reference) ? null : r.Reference.Trim(),
            Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(),
        });
        inv.PaidAmount += amount;
        inv.Status = inv.PaidAmount >= inv.Total ? SupplierInvoiceStatus.Paid : SupplierInvoiceStatus.PartiallyPaid;
        await db.SaveChangesAsync(ct);
        return await GetAsync(inv.Id, ct);
    }

    public async Task<SupplierInvoiceDto> CancelAsync(Guid id, ReasonRequest r, CancellationToken ct = default)
    {
        var inv = await db.SupplierInvoices.FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException("Supplier invoice", id);
        await access.EnsureAccessAsync(inv.BranchId, ct);
        if (inv.PaidAmount > 0 || inv.Status == SupplierInvoiceStatus.Cancelled)
            throw new BusinessRuleException("Only an unpaid invoice can be cancelled.");
        inv.Status = SupplierInvoiceStatus.Cancelled;
        inv.CancelReason = r.Reason.Trim();
        await db.SaveChangesAsync(ct);
        return await GetAsync(inv.Id, ct);
    }

    private static IQueryable<SupplierInvoice> Includes(IQueryable<SupplierInvoice> q) =>
        q.Include(i => i.Supplier).Include(i => i.PurchaseOrder).Include(i => i.Payments);

    private async Task<DateOnly> TodayAsync(CancellationToken ct)
    {
        var s = await BusinessDay.LoadSettingsAsync(db, ct);
        return BusinessDay.Of(clock.GetUtcNow().UtcDateTime, s.TimeZone, s.BusinessDayCutoff);
    }

    private Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IEnumerable<SupplierInvoice> invoices, CancellationToken ct) =>
        users.GetNamesAsync(invoices.SelectMany(i => i.Payments).Where(p => p.CreatedBy is not null).Select(p => p.CreatedBy!.Value), ct);

    private static SupplierInvoiceDto Map(SupplierInvoice i, DateOnly today, IReadOnlyDictionary<Guid, string> names) => new(
        i.Id, i.BranchId, i.SupplierId, i.Supplier!.Name, i.PurchaseOrderId, i.PurchaseOrder?.Number, i.InvoiceNumber, i.InvoiceDate,
        i.DueDate, i.NetAmount, i.VatAmount, i.Total, i.PaidAmount, i.Total - i.PaidAmount, i.Status,
        i.Status is SupplierInvoiceStatus.Unpaid or SupplierInvoiceStatus.PartiallyPaid && i.DueDate < today,
        i.Notes, i.CancelReason,
        i.Payments.OrderBy(p => p.PaidAt).Select(p => new SupplierPaymentDto(p.Id, p.PaidAt, p.Amount, p.Method, p.Reference, p.Note,
            p.CreatedBy is { } by ? names.GetValueOrDefault(by, "—") : "—")).ToList());
}
