using GasStation.Application.Common;
using GasStation.Application.Sales;
using GasStation.Application.Treasury;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Purchasing;

/// <summary>Branch running costs. Expenses paid from the safe are mirrored in the safe ledger, bank ones in the bank book.</summary>
public sealed class ExpenseService(IAppDbContext db, IBranchAccessService access, IUserDirectory users, TimeProvider clock) : IExpenseService
{
    private const string CategoryList = "EXPENSE_CATEGORY";

    public async Task<ExpensesDto> ListAsync(ExpenseQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var today = await TodayAsync(ct);
        var from = q.From ?? new DateOnly(today.Year, today.Month, 1);
        var to = q.To ?? today;
        if (to < from) throw new BusinessRuleException("The end date is before the start date.");

        var query = db.Expenses.AsNoTracking().Where(e => e.BranchId == q.BranchId && e.ExpenseDate >= from && e.ExpenseDate <= to);
        if (!string.IsNullOrWhiteSpace(q.CategoryCode)) query = query.Where(e => e.CategoryCode == q.CategoryCode);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim();
            query = query.Where(e => e.Description.Contains(term) || (e.Vendor != null && e.Vendor.Contains(term)) || (e.Reference != null && e.Reference.Contains(term)));
        }
        var live = await query.Where(e => !e.IsVoided).Select(e => new { e.CategoryCode, e.Total, e.VatAmount }).ToListAsync(ct);
        var byCategory = live.GroupBy(e => e.CategoryCode).Select(g => new ExpenseCategoryTotalDto(g.Key, g.Sum(e => e.Total)))
            .OrderByDescending(c => c.Total).ToList();

        var total = await query.CountAsync(ct);
        var page = await query.OrderByDescending(e => e.ExpenseDate).ThenByDescending(e => e.CreatedAt)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var names = await users.GetNamesAsync(page.Where(e => e.CreatedBy is not null).Select(e => e.CreatedBy!.Value), ct);
        return new ExpensesDto(from, to, live.Sum(e => e.Total), live.Sum(e => e.VatAmount), byCategory,
            new PagedResult<ExpenseDto>(page.Select(e => Map(e, names)).ToList(), q.SafePage, q.SafePageSize, total));
    }

    public async Task<ExpenseDto> CreateAsync(CreateExpenseRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        var code = r.CategoryCode.Trim().ToUpperInvariant();
        var known = await db.ReferenceDataValues.AsNoTracking().AnyAsync(v => v.IsActive && v.Category!.Code == CategoryList && v.Code == code, ct);
        if (!known) throw new BusinessRuleException($"Expense category '{code}' is not in the expense categories list.");
        var today = await TodayAsync(ct);
        var date = r.ExpenseDate ?? today;
        if (date > today) throw new BusinessRuleException("An expense cannot be dated in the future.");

        // The money leaves on the expense's own day, so back-dated expenses land on the right day in the safe and bank books.
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var paidAt = date == today ? clock.GetUtcNow().UtcDateTime
            : BusinessDay.Window(date, settings.TimeZone, settings.BusinessDayCutoff).EndUtc.AddSeconds(-1);

        var total = Vat.Money(r.Total);
        var vat = Vat.Money(r.VatAmount);
        var e = new Expense
        {
            BranchId = r.BranchId, CategoryCode = code, ExpenseDate = date, Description = r.Description.Trim(),
            Vendor = string.IsNullOrWhiteSpace(r.Vendor) ? null : r.Vendor.Trim(), NetAmount = total - vat, VatAmount = vat, Total = total,
            PaidFrom = r.PaidFrom, Reference = string.IsNullOrWhiteSpace(r.Reference) ? null : r.Reference.Trim(),
        };
        if (r.PaidFrom == ExpensePaidFrom.Bank)
        {
            if (r.BankAccountId is not { } accId) throw new BusinessRuleException("Choose the bank account that paid.");
            await Ledgers.RequireAccountAsync(db, accId, r.BranchId, ct);
            e.BankAccountId = accId;
            db.BankEntries.Add(new BankEntry
            {
                BranchId = r.BranchId, BankAccountId = accId, Kind = BankEntryKind.Expense, Amount = -total, OccurredAt = paidAt,
                Reference = e.Reference, Note = Clip(e.Description, 300), ExpenseId = e.Id,
            });
        }
        if (r.PaidFrom == ExpensePaidFrom.Safe)
        {
            var safe = (await db.CashMovements.AsNoTracking().Where(m => m.BranchId == r.BranchId).Select(m => m.Amount).ToListAsync(ct)).Sum();
            if (total > safe) throw new BusinessRuleException($"The safe holds {safe:0.00}; record this expense as paid by bank.");
            db.CashMovements.Add(new CashMovement
            {
                BranchId = r.BranchId, Kind = CashMovementKind.Expense, Amount = -total, OccurredAt = paidAt,
                Reference = e.Reference, Note = e.Description,
            });
        }
        db.Expenses.Add(e);
        await db.SaveChangesAsync(ct);
        return Map(e, await users.GetNamesAsync(e.CreatedBy is { } by ? [by] : [], ct));
    }

    public async Task<ExpenseDto> VoidAsync(Guid id, ReasonRequest r, CancellationToken ct = default)
    {
        var e = await db.Expenses.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Expense", id);
        await access.EnsureAccessAsync(e.BranchId, ct);
        if (e.IsVoided) throw new BusinessRuleException("This expense is already voided.");
        e.IsVoided = true;
        e.VoidReason = r.Reason.Trim();
        if (e.PaidFrom == ExpensePaidFrom.Safe)
        {
            // The cash goes back into the safe, as its own ledger line so the history stays intact.
            db.CashMovements.Add(new CashMovement
            {
                BranchId = e.BranchId, Kind = CashMovementKind.Expense, Amount = e.Total, OccurredAt = clock.GetUtcNow().UtcDateTime,
                Reference = e.Reference, Note = Clip($"Voided: {e.Description}. {e.VoidReason}", 300),
            });
        }
        else if (e.BankAccountId is { } accId)
        {
            // Back into the account the expense left, as its own line.
            db.BankEntries.Add(new BankEntry
            {
                BranchId = e.BranchId, BankAccountId = accId, Kind = BankEntryKind.Reversal, Amount = e.Total, OccurredAt = clock.GetUtcNow().UtcDateTime,
                Reference = e.Reference, Note = Clip($"Voided: {e.Description}. {e.VoidReason}", 300), ExpenseId = e.Id,
            });
        }
        await db.SaveChangesAsync(ct);
        return Map(e, await users.GetNamesAsync(e.CreatedBy is { } by ? [by] : [], ct));
    }

    private static string Clip(string v, int max) => v.Length <= max ? v : v[..max];

    private async Task<DateOnly> TodayAsync(CancellationToken ct)
    {
        var s = await BusinessDay.LoadSettingsAsync(db, ct);
        return BusinessDay.Of(clock.GetUtcNow().UtcDateTime, s.TimeZone, s.BusinessDayCutoff);
    }

    private static ExpenseDto Map(Expense e, IReadOnlyDictionary<Guid, string> names) => new(
        e.Id, e.BranchId, e.CategoryCode, e.ExpenseDate, e.Description, e.Vendor, e.NetAmount, e.VatAmount, e.Total, e.PaidFrom,
        e.Reference, e.IsVoided, e.VoidReason, e.CreatedBy is { } by ? names.GetValueOrDefault(by, "—") : "—", e.CreatedAt, e.BankAccountId);
}
