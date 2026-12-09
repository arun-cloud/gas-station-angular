using System.Globalization;
using System.Text.Json;
using GasStation.Application.Common;
using GasStation.Application.Reconciliation;
using GasStation.Domain.Entities;
using GasStation.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Insights;

/// <summary>
/// Alerts raised from the state of the station: low tanks, cash and wet stock variances, overdue supplier bills,
/// calibration due and pumps out of service. A scan raises what is true now and resolves what has cleared.
/// </summary>
public sealed class NotificationService(
    IAppDbContext db, IBranchAccessService access, ICurrentUser user, IReconciliationService recon, Zatca.IZatcaMonitorService zatcaMonitor,
    TimeProvider clock) : INotificationService
{
    /// <summary>How far back one-off events (a short shift, a wet stock loss) stay active.</summary>
    public const int EventWindowDays = 7;

    /// <summary>Kinds a cashier sees; managers and admins see all.</summary>
    private static readonly NotificationKind[] CashierKinds = [NotificationKind.LowTank, NotificationKind.PumpFault];

    public async Task<PagedResult<NotificationDto>> ListAsync(NotificationQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var query = Visible(q.BranchId);
        if (!q.IncludeResolved) query = query.Where(n => n.ResolvedAt == null);
        var total = await query.CountAsync(ct);
        var page = await query.OrderBy(n => n.ResolvedAt != null).ThenByDescending(n => n.Severity).ThenByDescending(n => n.RaisedAt)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var ids = page.Select(n => n.Id).ToList();
        var uid = user.UserId;
        var read = (await db.NotificationReads.AsNoTracking().Where(r => r.UserId == uid && ids.Contains(r.NotificationId))
            .Select(r => r.NotificationId).ToListAsync(ct)).ToHashSet();
        var items = page.Select(n => new NotificationDto(
            n.Id, n.BranchId, n.Kind, n.Severity, JsonSerializer.Deserialize<Dictionary<string, string>>(n.Params) ?? [], n.Link,
            n.RaisedAt, n.ResolvedAt, read.Contains(n.Id))).ToList();
        return new PagedResult<NotificationDto>(items, q.SafePage, q.SafePageSize, total);
    }

    public async Task<UnreadCountDto> UnreadCountAsync(Guid branchId, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var uid = user.UserId;
        var unread = await Visible(branchId).Where(n => n.ResolvedAt == null)
            .Where(n => !db.NotificationReads.Any(r => r.NotificationId == n.Id && r.UserId == uid))
            .Select(n => n.Severity).ToListAsync(ct);
        return new UnreadCountDto(unread.Count, unread.Count(s => s == NotificationSeverity.Critical));
    }

    public async Task MarkReadAsync(Guid id, CancellationToken ct = default)
    {
        var n = await db.Notifications.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Notification", id);
        await access.EnsureAccessAsync(n.BranchId, ct);
        var uid = user.UserId ?? throw new UnauthorizedException("You must be signed in.");
        if (await db.NotificationReads.AnyAsync(r => r.NotificationId == id && r.UserId == uid, ct)) return;
        db.NotificationReads.Add(new NotificationRead { NotificationId = id, UserId = uid, ReadAt = clock.GetUtcNow().UtcDateTime });
        await db.SaveChangesAsync(ct);
    }

    public async Task MarkAllReadAsync(Guid branchId, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var uid = user.UserId ?? throw new UnauthorizedException("You must be signed in.");
        var ids = await Visible(branchId).Where(n => n.ResolvedAt == null)
            .Where(n => !db.NotificationReads.Any(r => r.NotificationId == n.Id && r.UserId == uid)).Select(n => n.Id).ToListAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        db.NotificationReads.AddRange(ids.Select(id => new NotificationRead { NotificationId = id, UserId = uid, ReadAt = now }));
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<Notification> Visible(Guid branchId)
    {
        var q = db.Notifications.AsNoTracking().Where(n => n.BranchId == branchId);
        return user.Role == UserRole.Cashier ? q.Where(n => CashierKinds.Contains(n.Kind)) : q;
    }

    public async Task<int> ScanAsync(Guid branchId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var today = BusinessDay.Of(now, settings.TimeZone, settings.BusinessDayCutoff);
        var found = new List<(string Key, NotificationKind Kind, NotificationSeverity Severity, Dictionary<string, string> Params, string Link)>();
        static string N(decimal v, int dp = 0) => decimal.Round(v, dp).ToString(CultureInfo.InvariantCulture);

        // Low tanks
        var tanks = await db.Tanks.AsNoTracking().Include(t => t.FuelProduct).Where(t => t.BranchId == branchId && t.IsActive && t.CurrentLevel <= t.MinLevel).ToListAsync(ct);
        foreach (var t in tanks)
            found.Add(($"low-tank:{t.Id}", NotificationKind.LowTank,
                t.CurrentLevel <= t.MinLevel / 2 ? NotificationSeverity.Critical : NotificationSeverity.Warning,
                new() { ["tank"] = t.Number.ToString(CultureInfo.InvariantCulture), ["fuel"] = t.FuelProduct!.Code, ["litres"] = N(t.CurrentLevel), ["min"] = N(t.MinLevel) }, "/stock"));

        // Cash short or over beyond tolerance, recent shifts
        var since = now.AddDays(-EventWindowDays);
        var shifts = await db.Shifts.AsNoTracking().Where(s => s.BranchId == branchId && s.ClosedAt != null && s.ClosedAt >= since && s.CashVariance != null)
            .Select(s => new { s.Id, s.Number, s.BusinessDay, s.CashVariance }).ToListAsync(ct);
        foreach (var s in shifts.Where(s => Math.Abs(s.CashVariance!.Value) > settings.CashVarianceTolerance))
            found.Add(($"cash-var:{s.Id}", NotificationKind.CashVariance, NotificationSeverity.Warning,
                new() { ["shift"] = s.Number.ToString(CultureInfo.InvariantCulture), ["day"] = s.BusinessDay.ToString("yyyy-MM-dd"), ["amount"] = N(s.CashVariance!.Value, 2) },
                $"/shifts/{s.Id}"));

        // Wet stock outside tolerance, recent dip periods
        foreach (var w in (await recon.WetStockForSystemAsync(branchId, since, now, ct)).Where(w => w.Flag != StockFlag.Ok))
            found.Add(($"wet:{w.TankId}:{w.To:yyyyMMddHHmmss}", NotificationKind.WetStockVariance,
                Math.Abs(w.VariancePercent ?? 0) >= settings.WetStockTolerancePercent * 4 ? NotificationSeverity.Critical : NotificationSeverity.Warning,
                new() { ["tank"] = w.TankNumber.ToString(CultureInfo.InvariantCulture), ["fuel"] = w.FuelProduct.Code, ["litres"] = N(w.VarianceLitres, 1), ["flag"] = w.Flag.ToString() },
                "/reconciliation"));

        // Supplier bills past due
        var bills = await db.SupplierInvoices.AsNoTracking().Include(i => i.Supplier)
            .Where(i => i.BranchId == branchId && (i.Status == SupplierInvoiceStatus.Unpaid || i.Status == SupplierInvoiceStatus.PartiallyPaid) && i.DueDate < today)
            .ToListAsync(ct);
        foreach (var i in bills)
            found.Add(($"ap-overdue:{i.Id}", NotificationKind.OverdueBill, today.DayNumber - i.DueDate.DayNumber > 30 ? NotificationSeverity.Critical : NotificationSeverity.Warning,
                new() { ["supplier"] = i.Supplier!.Name, ["invoice"] = i.InvoiceNumber, ["amount"] = N(i.Total - i.PaidAmount, 2), ["due"] = i.DueDate.ToString("yyyy-MM-dd") },
                "/payables"));

        // Meters overdue for calibration or failed their last check
        var nozzles = await db.Nozzles.AsNoTracking().Include(n => n.Dispenser)
            .Where(n => n.IsActive && n.Dispenser!.IsActive && n.Dispenser.BranchId == branchId).Select(n => new { n.Id, n.Number, Pump = n.Dispenser!.Number }).ToListAsync(ct);
        var nozzleIds = nozzles.Select(n => n.Id).ToList();
        var latest = (await db.CalibrationRecords.AsNoTracking().Where(c => nozzleIds.Contains(c.NozzleId)).ToListAsync(ct))
            .GroupBy(c => c.NozzleId).ToDictionary(g => g.Key, g => g.MaxBy(c => c.CalibratedAt)!);
        foreach (var n in nozzles)
        {
            if (!latest.TryGetValue(n.Id, out var last)) continue; // never calibrated: shown on the calibration page, not raised every scan
            var failed = last.Result == CalibrationResult.Fail;
            if (!failed && (last.NextDueOn is not { } due || due >= today)) continue;
            found.Add(($"cal:{n.Id}", NotificationKind.CalibrationDue, failed ? NotificationSeverity.Critical : NotificationSeverity.Warning,
                new() { ["pump"] = n.Pump.ToString(CultureInfo.InvariantCulture), ["nozzle"] = n.Number.ToString(CultureInfo.InvariantCulture), ["failed"] = failed ? "1" : "0" },
                "/calibration"));
        }

        // Pumps out of service, or serious faults still open
        var faults = await db.MaintenanceLogs.AsNoTracking().Include(m => m.Dispenser)
            .Where(m => m.BranchId == branchId && m.Status != FaultStatus.Resolved && (m.PumpOutOfService || m.Severity == FaultSeverity.High))
            .ToListAsync(ct);
        foreach (var f in faults)
            found.Add(($"fault:{f.Id}", NotificationKind.PumpFault, f.PumpOutOfService ? NotificationSeverity.Critical : NotificationSeverity.Warning,
                new() { ["title"] = f.Title, ["pump"] = f.Dispenser?.Number.ToString(CultureInfo.InvariantCulture) ?? "" }, "/maintenance"));

        // E-invoicing: anything the ZATCA monitor fails on in the recent window, one alert per branch and check.
        var zatca = await zatcaMonitor.CheckForSystemAsync(new Zatca.ZatcaQuery { BranchId = branchId, From = today.AddDays(-EventWindowDays), To = today }, ct);
        foreach (var c in zatca.Seller.Concat(zatca.InvoiceChecks).Where(c => c.Status == Zatca.ZatcaCheckStatus.Fail))
            found.Add(($"zatca:{branchId}:{c.Code}", NotificationKind.ZatcaIssue,
                c.Code is "chain" or "sequence" ? NotificationSeverity.Critical : NotificationSeverity.Warning,
                new() { ["check"] = c.Code, ["count"] = c.Count.ToString(CultureInfo.InvariantCulture) }, "/zatca"));

        // Upsert what is true now; resolve what has cleared.
        var existing = await db.Notifications.Where(n => n.BranchId == branchId && n.ResolvedAt == null).ToListAsync(ct);
        var keys = found.Select(f => f.Key).ToHashSet();
        foreach (var gone in existing.Where(e => !keys.Contains(e.Key))) gone.ResolvedAt = now;
        var raised = 0;
        var byKey = existing.ToDictionary(e => e.Key);
        var foundKeys = found.Select(f => f.Key).ToList();
        var resolvedSameKey = await db.Notifications.Where(n => n.ResolvedAt != null && foundKeys.Contains(n.Key)).ToDictionaryAsync(n => n.Key, ct);
        foreach (var f in found)
        {
            var json = JsonSerializer.Serialize(f.Params);
            if (byKey.TryGetValue(f.Key, out var n) || resolvedSameKey.TryGetValue(f.Key, out n))
            {
                if (n.ResolvedAt is not null)
                {
                    // Came back after clearing: raise it again, unread for everyone.
                    n.ResolvedAt = null; n.RaisedAt = now; raised++;
                    var id = n.Id;
                    db.NotificationReads.RemoveRange(await db.NotificationReads.Where(r => r.NotificationId == id).ToListAsync(ct));
                }
                n.Severity = f.Severity; n.Params = json; n.Link = f.Link; n.LastSeenAt = now;
                continue;
            }
            db.Notifications.Add(new Notification
            {
                BranchId = branchId, Kind = f.Kind, Severity = f.Severity, Key = f.Key, Params = json, Link = f.Link, RaisedAt = now, LastSeenAt = now,
            });
            raised++;
        }
        await db.SaveChangesAsync(ct);
        return raised;
    }
}
