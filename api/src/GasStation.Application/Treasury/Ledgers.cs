using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Treasury;

/// <summary>
/// Balances of the two money books, the branch safe and the bank accounts. Sums run in memory because SQLite (demo and
/// tests) cannot sum decimals in SQL; one branch's books are small.
/// </summary>
public static class Ledgers
{
    /// <summary>Bank lines a manager may enter by hand; the rest come from deposits, payments, expenses and transfers.</summary>
    public static readonly IReadOnlySet<BankEntryKind> ManualBankKinds = new HashSet<BankEntryKind>
    {
        BankEntryKind.CardSettlement, BankEntryKind.Withdrawal, BankEntryKind.BankCharge, BankEntryKind.OtherIn, BankEntryKind.OtherOut,
    };

    /// <summary>True when money of this kind leaves the account.</summary>
    public static bool IsOutflow(BankEntryKind kind) =>
        kind is BankEntryKind.SupplierPayment or BankEntryKind.Expense or BankEntryKind.TransferOut or BankEntryKind.Withdrawal
            or BankEntryKind.BankCharge or BankEntryKind.OtherOut;

    public static async Task<decimal> SafeBalanceAsync(IAppDbContext db, Guid branchId, CancellationToken ct) =>
        (await db.CashMovements.AsNoTracking().Where(m => m.BranchId == branchId).Select(m => m.Amount).ToListAsync(ct)).Sum();

    public static async Task<decimal> BankBalanceAsync(IAppDbContext db, Guid accountId, CancellationToken ct) =>
        (await db.BankEntries.AsNoTracking().Where(e => e.BankAccountId == accountId).Select(e => e.Amount).ToListAsync(ct)).Sum();

    /// <summary>Balance of every account, keyed by account id.</summary>
    public static async Task<IReadOnlyDictionary<Guid, decimal>> BankBalancesAsync(IAppDbContext db, IReadOnlyCollection<Guid> accountIds, CancellationToken ct) =>
        (await db.BankEntries.AsNoTracking().Where(e => accountIds.Contains(e.BankAccountId)).Select(e => new { e.BankAccountId, e.Amount }).ToListAsync(ct))
            .GroupBy(e => e.BankAccountId).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));

    /// <summary>An active bank account of the branch, or a business-rule error that says what is wrong.</summary>
    public static async Task<BankAccount> RequireAccountAsync(IAppDbContext db, Guid accountId, Guid branchId, CancellationToken ct)
    {
        var account = await db.BankAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == accountId, ct)
            ?? throw new NotFoundException("Bank account", accountId);
        if (account.BranchId != branchId) throw new BusinessRuleException("The bank account belongs to another branch.");
        if (!account.IsActive) throw new BusinessRuleException($"The bank account {account.AccountName} is closed.");
        return account;
    }

    public static BranchRefDto Ref(Branch b) => new(b.Id, b.Code, b.Name, b.NameAr);

    /// <summary>Next free transfer number for the year: TR-2026-00001.</summary>
    public static async Task<string> NextTransferNumberAsync(IAppDbContext db, DateTime now, CancellationToken ct)
    {
        var prefix = $"TR-{now.Year}-";
        var taken = await db.BranchTransfers.AsNoTracking().Where(t => t.Number.StartsWith(prefix)).Select(t => t.Number).ToListAsync(ct);
        var next = taken.Select(n => int.TryParse(n[prefix.Length..], out var v) ? v : 0).DefaultIfEmpty(0).Max() + 1;
        return $"{prefix}{next:00000}";
    }
}
