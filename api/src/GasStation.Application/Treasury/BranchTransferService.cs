using GasStation.Application.Common;
using GasStation.Application.Sales;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Treasury;

/// <summary>
/// Money moved between branches, and what the branches owe one another. The owner's transfers are booked at once; a
/// manager's wait for the owner, and only an approved transfer moves the safes or bank accounts.
/// </summary>
public sealed class BranchTransferService(
    IAppDbContext db, IBranchAccessService access, ICurrentUser user, IUserDirectory users, TimeProvider clock) : IBranchTransferService
{
    private const int MaxNumberAttempts = 5;

    public async Task<PagedResult<BranchTransferDto>> ListAsync(BranchTransferQuery q, CancellationToken ct = default)
    {
        var visible = await access.GetAccessibleBranchIdsAsync(ct);
        var query = db.BranchTransfers.AsNoTracking().Include(t => t.FromBranch).Include(t => t.ToBranch).AsQueryable();
        if (visible is not null) query = query.Where(t => visible.Contains(t.FromBranchId) || visible.Contains(t.ToBranchId));
        if (q.BranchId is { } b) query = query.Where(t => t.FromBranchId == b || t.ToBranchId == b);
        if (q.Status is { } s) query = query.Where(t => t.Status == s);
        if (!string.IsNullOrWhiteSpace(q.Search)) query = query.Where(t => t.Number.Contains(q.Search.Trim()) || (t.Reference != null && t.Reference.Contains(q.Search.Trim())));
        var total = await query.CountAsync(ct);
        var page = await query.OrderBy(t => t.Status != BranchTransferStatus.Pending).ThenByDescending(t => t.OccurredAt).ThenByDescending(t => t.CreatedAt)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        return new PagedResult<BranchTransferDto>(await MapAsync(page, ct), q.SafePage, q.SafePageSize, total);
    }

    public async Task<BranchTransferDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var t = await LoadAsync(id, false, ct);
        await EnsureVisibleAsync(t, ct);
        return (await MapAsync([t], ct))[0];
    }

    public async Task<BranchTransferDto> CreateAsync(CreateBranchTransferRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.FromBranchId, ct);
        var to = await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == r.ToBranchId, ct) ?? throw new NotFoundException("Branch", r.ToBranchId);
        if (!to.IsActive) throw new BusinessRuleException($"{to.Name} is not an active branch.");
        if (r.FromBankAccountId is { } fromAcc) await Ledgers.RequireAccountAsync(db, fromAcc, r.FromBranchId, ct);
        if (r.ToBankAccountId is { } toAcc) await Ledgers.RequireAccountAsync(db, toAcc, r.ToBranchId, ct);

        var now = clock.GetUtcNow().UtcDateTime;
        var at = r.OccurredAt?.ToUniversalTime() ?? now;
        if (at > now.AddMinutes(5)) throw new BusinessRuleException("A transfer cannot be dated in the future.");
        var amount = Vat.Money(r.Amount);
        if (r.FromBankAccountId is null)
        {
            var safe = await Ledgers.SafeBalanceAsync(db, r.FromBranchId, ct);
            if (amount > safe) throw new BusinessRuleException($"The safe holds {safe:0.00}; a transfer from it cannot be larger.");
        }

        for (var attempt = 1; ; attempt++)
        {
            var t = new BranchTransfer
            {
                Number = await Ledgers.NextTransferNumberAsync(db, now, ct), Kind = BranchTransferKind.Money, Status = BranchTransferStatus.Pending,
                FromBranchId = r.FromBranchId, ToBranchId = r.ToBranchId, Amount = amount, OccurredAt = at,
                FromBankAccountId = r.FromBankAccountId, ToBankAccountId = r.ToBankAccountId,
                Reference = string.IsNullOrWhiteSpace(r.Reference) ? null : r.Reference.Trim(),
                Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(),
            };
            db.BranchTransfers.Add(t);
            // The owner's own transfer needs nobody's approval.
            if (user.IsAdmin) await BookAsync(t, now, ct);
            try
            {
                await db.SaveChangesAsync(ct);
                return await GetAsync(t.Id, ct);
            }
            catch (DbUpdateException) when (attempt < MaxNumberAttempts)
            {
                // Someone took this number at the same moment; read the sequence again.
                db.DiscardChanges();
            }
        }
    }

    public async Task<BranchTransferDto> ApproveAsync(Guid id, CancellationToken ct = default)
    {
        if (!user.IsAdmin) throw new ForbiddenException("Only the owner can approve a transfer.");
        var t = await LoadAsync(id, true, ct);
        if (t.Status != BranchTransferStatus.Pending) throw new BusinessRuleException("Only a pending transfer can be approved.");
        await BookAsync(t, clock.GetUtcNow().UtcDateTime, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<BranchTransferDto> RejectAsync(Guid id, string reason, CancellationToken ct = default)
    {
        if (!user.IsAdmin) throw new ForbiddenException("Only the owner can reject a transfer.");
        var t = await LoadAsync(id, true, ct);
        if (t.Status != BranchTransferStatus.Pending) throw new BusinessRuleException("Only a pending transfer can be rejected.");
        t.Status = BranchTransferStatus.Rejected;
        t.DecidedBy = user.UserId;
        t.DecidedAt = clock.GetUtcNow().UtcDateTime;
        t.RejectReason = reason.Trim();
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<BranchTransferDto> CancelAsync(Guid id, CancellationToken ct = default)
    {
        var t = await LoadAsync(id, true, ct);
        await EnsureVisibleAsync(t, ct);
        if (t.Status != BranchTransferStatus.Pending) throw new BusinessRuleException("Only a pending transfer can be withdrawn.");
        if (t.CreatedBy != user.UserId && !user.IsAdmin) throw new ForbiddenException("Only the person who entered the transfer can withdraw it.");
        t.Status = BranchTransferStatus.Cancelled;
        t.DecidedBy = user.UserId;
        t.DecidedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<MoneyPositionDto> PositionAsync(CancellationToken ct = default)
    {
        var visible = await access.GetAccessibleBranchIdsAsync(ct);
        var branches = await db.Branches.AsNoTracking().Where(b => b.IsActive && (visible == null || visible.Contains(b.Id)))
            .OrderBy(b => b.Code).ToListAsync(ct);
        var ids = branches.Select(b => b.Id).ToList();

        var cash = (await db.CashMovements.AsNoTracking().Where(m => ids.Contains(m.BranchId)).Select(m => new { m.BranchId, m.Amount }).ToListAsync(ct))
            .GroupBy(m => m.BranchId).ToDictionary(g => g.Key, g => g.Sum(m => m.Amount));
        var bank = (await db.BankEntries.AsNoTracking().Where(e => ids.Contains(e.BranchId)).Select(e => new { e.BranchId, e.Amount }).ToListAsync(ct))
            .GroupBy(e => e.BranchId).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));

        var transfers = await db.BranchTransfers.AsNoTracking()
            .Where(t => (t.Status == BranchTransferStatus.Approved || t.Status == BranchTransferStatus.Pending)
                && (visible == null || visible.Contains(t.FromBranchId) || visible.Contains(t.ToBranchId)))
            .Select(t => new { t.FromBranchId, t.ToBranchId, t.Amount, t.Status }).ToListAsync(ct);
        var pending = transfers.Where(t => t.Status == BranchTransferStatus.Pending).ToList();

        // Every approved transfer makes the receiver owe the sender; net each pair of branches once.
        var net = new Dictionary<(Guid, Guid), decimal>();
        foreach (var t in transfers.Where(t => t.Status == BranchTransferStatus.Approved))
        {
            var key = t.FromBranchId.CompareTo(t.ToBranchId) < 0 ? (t.FromBranchId, t.ToBranchId) : (t.ToBranchId, t.FromBranchId);
            // Positive: the second branch of the pair owes the first.
            net[key] = net.GetValueOrDefault(key) + (key.Item1 == t.FromBranchId ? t.Amount : -t.Amount);
        }
        var otherIds = net.Keys.SelectMany(k => new[] { k.Item1, k.Item2 }).Where(id => !ids.Contains(id)).Distinct().ToList();
        var names = branches.ToDictionary(b => b.Id, Ledgers.Ref);
        foreach (var b in await db.Branches.AsNoTracking().Where(b => otherIds.Contains(b.Id)).ToListAsync(ct)) names[b.Id] = Ledgers.Ref(b);

        var debts = net.Where(kv => kv.Value != 0).Select(kv => kv.Value > 0
                ? new BranchDebtDto(names[kv.Key.Item2], names[kv.Key.Item1], kv.Value)
                : new BranchDebtDto(names[kv.Key.Item1], names[kv.Key.Item2], -kv.Value))
            .OrderByDescending(d => d.Amount).ToList();

        var rows = branches.Select(b => new BranchPositionDto(
            names[b.Id], cash.GetValueOrDefault(b.Id), bank.GetValueOrDefault(b.Id),
            debts.Where(d => d.Creditor.Id == b.Id).Sum(d => d.Amount), debts.Where(d => d.Debtor.Id == b.Id).Sum(d => d.Amount),
            pending.Count(t => t.FromBranchId == b.Id || t.ToBranchId == b.Id))).ToList();
        return new MoneyPositionDto(rows, rows.Sum(r => r.Cash), rows.Sum(r => r.Bank), debts, user.IsAdmin ? pending.Count : 0);
    }

    public async Task<IReadOnlyList<TransferDestinationDto>> DestinationsAsync(CancellationToken ct = default)
    {
        var branches = await db.Branches.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Code).ToListAsync(ct);
        var accounts = await db.BankAccounts.AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.AccountName).ToListAsync(ct);
        return branches.Select(b => new TransferDestinationDto(Ledgers.Ref(b),
            accounts.Where(a => a.BranchId == b.Id).Select(a => new BankAccountOptionDto(a.Id, a.BankName, a.AccountName)).ToList())).ToList();
    }

    /// <summary>Approves the transfer and moves the money: out of the sender's safe or bank, into the receiver's.</summary>
    private async Task BookAsync(BranchTransfer t, DateTime now, CancellationToken ct)
    {
        t.Status = BranchTransferStatus.Approved;
        t.DecidedBy = user.UserId;
        t.DecidedAt = now;
        if (t.Kind != BranchTransferKind.Money) return;

        var note = t.Note ?? t.Number;
        if (t.FromBankAccountId is { } fromAcc)
        {
            await Ledgers.RequireAccountAsync(db, fromAcc, t.FromBranchId, ct);
            db.BankEntries.Add(new BankEntry
            {
                BranchId = t.FromBranchId, BankAccountId = fromAcc, Kind = BankEntryKind.TransferOut, Amount = -t.Amount, OccurredAt = t.OccurredAt,
                Reference = t.Number, Note = note, BranchTransferId = t.Id,
            });
        }
        else
        {
            var safe = await Ledgers.SafeBalanceAsync(db, t.FromBranchId, ct);
            if (t.Amount > safe) throw new BusinessRuleException($"The sending safe holds {safe:0.00}; it cannot send {t.Amount:0.00}.");
            db.CashMovements.Add(new CashMovement
            {
                BranchId = t.FromBranchId, Kind = CashMovementKind.TransferOut, Amount = -t.Amount, OccurredAt = t.OccurredAt,
                Reference = t.Number, Note = note, BranchTransferId = t.Id,
            });
        }

        if (t.ToBankAccountId is { } toAcc)
        {
            await Ledgers.RequireAccountAsync(db, toAcc, t.ToBranchId, ct);
            db.BankEntries.Add(new BankEntry
            {
                BranchId = t.ToBranchId, BankAccountId = toAcc, Kind = BankEntryKind.TransferIn, Amount = t.Amount, OccurredAt = t.OccurredAt,
                Reference = t.Number, Note = note, BranchTransferId = t.Id,
            });
        }
        else
        {
            db.CashMovements.Add(new CashMovement
            {
                BranchId = t.ToBranchId, Kind = CashMovementKind.TransferIn, Amount = t.Amount, OccurredAt = t.OccurredAt,
                Reference = t.Number, Note = note, BranchTransferId = t.Id,
            });
        }
    }

    private async Task<BranchTransfer> LoadAsync(Guid id, bool track, CancellationToken ct)
    {
        var q = db.BranchTransfers.Include(t => t.FromBranch).Include(t => t.ToBranch);
        return await (track ? q : q.AsNoTracking()).FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("Branch transfer", id);
    }

    private async Task EnsureVisibleAsync(BranchTransfer t, CancellationToken ct)
    {
        var visible = await access.GetAccessibleBranchIdsAsync(ct);
        if (visible is not null && !visible.Contains(t.FromBranchId) && !visible.Contains(t.ToBranchId)) throw new ForbiddenException();
    }

    private async Task<IReadOnlyList<BranchTransferDto>> MapAsync(IReadOnlyList<BranchTransfer> list, CancellationToken ct)
    {
        var accountIds = list.SelectMany(t => new[] { t.FromBankAccountId, t.ToBankAccountId }).OfType<Guid>().Distinct().ToList();
        var accounts = await db.BankAccounts.AsNoTracking().Where(a => accountIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => $"{a.BankName} · {a.AccountName}", ct);
        var names = await users.GetNamesAsync(list.SelectMany(t => new[] { t.CreatedBy, t.DecidedBy }).OfType<Guid>().Distinct(), ct);
        return list.Select(t => new BranchTransferDto(
            t.Id, t.Number, t.Kind, t.Status, Ledgers.Ref(t.FromBranch!), Ledgers.Ref(t.ToBranch!), t.Amount, t.OccurredAt,
            t.FromBankAccountId is { } f ? accounts.GetValueOrDefault(f) : null, t.ToBankAccountId is { } to ? accounts.GetValueOrDefault(to) : null,
            t.SupplierPaymentId, t.Reference, t.Note, t.CreatedBy is { } by ? names.GetValueOrDefault(by, "—") : "—", t.CreatedAt,
            t.DecidedBy is { } d ? names.GetValueOrDefault(d, "—") : null, t.DecidedAt, t.RejectReason,
            CanDecide: user.IsAdmin && t.Status == BranchTransferStatus.Pending,
            CanCancel: t.Status == BranchTransferStatus.Pending && (t.CreatedBy == user.UserId || user.IsAdmin))).ToList();
    }
}
