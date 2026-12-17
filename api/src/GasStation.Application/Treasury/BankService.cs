using GasStation.Application.Common;
using GasStation.Application.Sales;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Treasury;

/// <summary>
/// The bank book: a signed ledger per bank account. Deposits from the safe, bank supplier payments, bank expenses and
/// transfers write to it on their own; card settlements, withdrawals, charges and other money are entered here.
/// </summary>
public sealed class BankService(IAppDbContext db, IBranchAccessService access, IUserDirectory users, TimeProvider clock) : IBankService
{
    public async Task<IReadOnlyList<BankAccountDto>> ListAsync(Guid branchId, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var accounts = await db.BankAccounts.AsNoTracking().Where(a => a.BranchId == branchId)
            .OrderByDescending(a => a.IsActive).ThenBy(a => a.AccountName).ToListAsync(ct);
        var balances = await Ledgers.BankBalancesAsync(db, accounts.Select(a => a.Id).ToList(), ct);
        return accounts.Select(a => Map(a, balances.GetValueOrDefault(a.Id))).ToList();
    }

    public async Task<BankAccountDto> CreateAsync(CreateBankAccountRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        if (!await db.Branches.AnyAsync(b => b.Id == r.BranchId, ct)) throw new NotFoundException("Branch", r.BranchId);
        var name = r.AccountName.Trim();
        if (await db.BankAccounts.AnyAsync(a => a.BranchId == r.BranchId && a.AccountName == name, ct))
            throw new ConflictException($"The branch already has an account called {name}.");
        var now = clock.GetUtcNow().UtcDateTime;
        var openedAt = r.OpeningDate?.ToUniversalTime() ?? now;
        if (openedAt > now.AddMinutes(5)) throw new BusinessRuleException("The opening date cannot be in the future.");

        var account = new BankAccount
        {
            BranchId = r.BranchId, BankName = r.BankName.Trim(), AccountName = name,
            AccountNumber = string.IsNullOrWhiteSpace(r.AccountNumber) ? null : r.AccountNumber.Trim().Replace(" ", "").ToUpperInvariant(),
        };
        db.BankAccounts.Add(account);
        var opening = Vat.Money(r.OpeningBalance);
        if (opening != 0)
            db.BankEntries.Add(new BankEntry
            {
                BranchId = r.BranchId, BankAccountId = account.Id, Kind = BankEntryKind.OpeningBalance, Amount = opening, OccurredAt = openedAt,
                Note = "Opening balance",
            });
        await db.SaveChangesAsync(ct);
        return Map(account, opening);
    }

    public async Task<BankAccountDto> UpdateAsync(Guid id, UpdateBankAccountRequest r, CancellationToken ct = default)
    {
        var account = await db.BankAccounts.FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException("Bank account", id);
        await access.EnsureAccessAsync(account.BranchId, ct);
        var name = r.AccountName.Trim();
        if (await db.BankAccounts.AnyAsync(a => a.BranchId == account.BranchId && a.AccountName == name && a.Id != id, ct))
            throw new ConflictException($"The branch already has an account called {name}.");
        account.BankName = r.BankName.Trim();
        account.AccountName = name;
        account.AccountNumber = string.IsNullOrWhiteSpace(r.AccountNumber) ? null : r.AccountNumber.Trim().Replace(" ", "").ToUpperInvariant();
        account.IsActive = r.IsActive;
        await db.SaveChangesAsync(ct);
        return Map(account, await Ledgers.BankBalanceAsync(db, id, ct));
    }

    public async Task<BankBookDto> GetBookAsync(Guid id, BankEntryQuery q, CancellationToken ct = default)
    {
        var account = await db.BankAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException("Bank account", id);
        await access.EnsureAccessAsync(account.BranchId, ct);

        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var today = BusinessDay.Of(clock.GetUtcNow().UtcDateTime, settings.TimeZone, settings.BusinessDayCutoff);
        var (monthStart, _) = BusinessDay.Window(new DateOnly(today.Year, today.Month, 1), settings.TimeZone, settings.BusinessDayCutoff);
        var all = await db.BankEntries.AsNoTracking().Where(e => e.BankAccountId == id)
            .Select(e => new { e.Amount, e.OccurredAt, e.Kind }).ToListAsync(ct);
        var month = all.Where(e => e.OccurredAt >= monthStart && e.Kind != BankEntryKind.OpeningBalance).ToList();

        var query = db.BankEntries.AsNoTracking().Where(e => e.BankAccountId == id);
        if (q.Kind is { } k) query = query.Where(e => e.Kind == k);
        var total = await query.CountAsync(ct);
        var page = await query.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.CreatedAt)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var names = await users.GetNamesAsync(page.Where(e => e.CreatedBy is not null).Select(e => e.CreatedBy!.Value), ct);
        return new BankBookDto(Map(account, all.Sum(e => e.Amount)), month.Where(e => e.Amount > 0).Sum(e => e.Amount),
            -month.Where(e => e.Amount < 0).Sum(e => e.Amount),
            new PagedResult<BankEntryDto>(page.Select(e => Map(e, names)).ToList(), q.SafePage, q.SafePageSize, total));
    }

    public async Task<BankEntryDto> RecordAsync(Guid id, RecordBankEntryRequest r, CancellationToken ct = default)
    {
        var account = await db.BankAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException("Bank account", id);
        await access.EnsureAccessAsync(account.BranchId, ct);
        if (!account.IsActive) throw new BusinessRuleException($"The bank account {account.AccountName} is closed.");
        var now = clock.GetUtcNow().UtcDateTime;
        var at = r.OccurredAt?.ToUniversalTime() ?? now;
        if (at > now.AddMinutes(5)) throw new BusinessRuleException("A bank entry cannot be dated in the future.");
        var amount = Vat.Money(r.Amount);
        var reference = string.IsNullOrWhiteSpace(r.Reference) ? null : r.Reference.Trim();
        var note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim();

        var entry = new BankEntry
        {
            BranchId = account.BranchId, BankAccountId = id, Kind = r.Kind, Amount = Ledgers.IsOutflow(r.Kind) ? -amount : amount,
            OccurredAt = at, Reference = reference, Note = note,
        };
        if (r.Kind == BankEntryKind.Withdrawal)
        {
            // Cash drawn from the bank lands in the branch safe.
            var cash = new CashMovement
            {
                BranchId = account.BranchId, Kind = CashMovementKind.BankWithdrawal, Amount = amount, OccurredAt = at,
                BankName = account.BankName, Reference = reference, Note = note,
            };
            db.CashMovements.Add(cash);
            entry.CashMovementId = cash.Id;
        }
        db.BankEntries.Add(entry);
        await db.SaveChangesAsync(ct);
        return Map(entry, await users.GetNamesAsync(entry.CreatedBy is { } by ? [by] : [], ct));
    }

    private static BankAccountDto Map(BankAccount a, decimal balance) =>
        new(a.Id, a.BranchId, a.BankName, a.AccountName, a.AccountNumber, a.IsActive, balance);

    private static BankEntryDto Map(BankEntry e, IReadOnlyDictionary<Guid, string> names) => new(
        e.Id, e.Kind, e.Amount, e.OccurredAt, e.Reference, e.Note, e.CreatedBy is { } by ? names.GetValueOrDefault(by, "—") : "—",
        e.SupplierPaymentId, e.ExpenseId, e.BranchTransferId);
}
