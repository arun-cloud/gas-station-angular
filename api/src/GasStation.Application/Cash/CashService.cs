using GasStation.Application.Common;
using GasStation.Application.Sales;
using GasStation.Application.Treasury;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Cash;

/// <summary>The branch safe: a signed ledger fed by shifts (floats, drops, handovers) and emptied by bank deposits into the bank book.</summary>
public sealed class CashService(IAppDbContext db, IBranchAccessService access, IUserDirectory users, TimeProvider clock) : ICashService
{
    public async Task<SafeDto> GetSafeAsync(SafeQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var balance = await BalanceAsync(q.BranchId, ct);

        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var today = BusinessDay.Of(clock.GetUtcNow().UtcDateTime, settings.TimeZone, settings.BusinessDayCutoff);
        var (monthStart, _) = BusinessDay.Window(new DateOnly(today.Year, today.Month, 1), settings.TimeZone, settings.BusinessDayCutoff);
        var deposited = -(await db.CashMovements.AsNoTracking()
            .Where(m => m.BranchId == q.BranchId && m.Kind == CashMovementKind.BankDeposit && m.OccurredAt >= monthStart)
            .Select(m => m.Amount).ToListAsync(ct)).Sum();

        var query = db.CashMovements.AsNoTracking().Where(m => m.BranchId == q.BranchId);
        if (q.Kind is not null) query = query.Where(m => m.Kind == q.Kind);
        var total = await query.CountAsync(ct);
        var page = await query.OrderByDescending(m => m.OccurredAt).ThenByDescending(m => m.CreatedAt)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var names = await users.GetNamesAsync(page.Where(m => m.CreatedBy is not null).Select(m => m.CreatedBy!.Value), ct);
        var items = page.Select(m => Map(m, names)).ToList();
        return new SafeDto(balance, deposited, new PagedResult<CashMovementDto>(items, q.SafePage, q.SafePageSize, total));
    }

    public async Task<CashMovementDto> DepositAsync(BankDepositRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        var account = await Ledgers.RequireAccountAsync(db, r.BankAccountId, r.BranchId, ct);
        var amount = Vat.Money(r.Amount);
        var balance = await BalanceAsync(r.BranchId, ct);
        if (amount > balance)
            throw new BusinessRuleException($"The safe holds {balance:0.00}; a deposit cannot be larger.");
        var now = clock.GetUtcNow().UtcDateTime;
        var at = r.DepositedAt?.ToUniversalTime() ?? now;
        if (at > now.AddMinutes(5)) throw new BusinessRuleException("A deposit cannot be dated in the future.");

        var m = new CashMovement
        {
            BranchId = r.BranchId, Kind = CashMovementKind.BankDeposit, Amount = -amount, OccurredAt = at,
            BankName = account.BankName, Reference = r.Reference.Trim(), Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(),
        };
        db.CashMovements.Add(m);
        db.BankEntries.Add(new BankEntry
        {
            BranchId = r.BranchId, BankAccountId = account.Id, Kind = BankEntryKind.Deposit, Amount = amount, OccurredAt = at,
            Reference = m.Reference, Note = m.Note, CashMovementId = m.Id,
        });
        await db.SaveChangesAsync(ct);
        return Map(m, await users.GetNamesAsync(m.CreatedBy is { } id ? [id] : [], ct));
    }

    public async Task<CashMovementDto> AdjustAsync(SafeAdjustmentRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        var m = new CashMovement
        {
            BranchId = r.BranchId, Kind = CashMovementKind.Adjustment, Amount = Vat.Money(r.Amount),
            OccurredAt = clock.GetUtcNow().UtcDateTime, Note = r.Note.Trim(),
        };
        db.CashMovements.Add(m);
        await db.SaveChangesAsync(ct);
        return Map(m, await users.GetNamesAsync(m.CreatedBy is { } id ? [id] : [], ct));
    }

    private Task<decimal> BalanceAsync(Guid branchId, CancellationToken ct) => Ledgers.SafeBalanceAsync(db, branchId, ct);

    private static CashMovementDto Map(CashMovement m, IReadOnlyDictionary<Guid, string> names) => new(
        m.Id, m.Kind, m.Amount, m.OccurredAt, m.ShiftId, m.BankName, m.Reference, m.Note,
        m.CreatedBy is { } by ? names.GetValueOrDefault(by, "—") : "—");
}
