using GasStation.Application.Common;
using GasStation.Application.Sales;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Maintenance;

/// <summary>Fault log. A fault that takes a pump out of service stops sales on it until the fault is resolved.</summary>
public sealed class MaintenanceService(IAppDbContext db, IBranchAccessService access, IUserDirectory users, TimeProvider clock) : IMaintenanceService
{
    public async Task<PagedResult<MaintenanceLogDto>> ListAsync(MaintenanceQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var query = db.MaintenanceLogs.AsNoTracking().Include(m => m.Dispenser).Include(m => m.Tank).Where(m => m.BranchId == q.BranchId);
        if (string.Equals(q.Status, "open", StringComparison.OrdinalIgnoreCase))
            query = query.Where(m => m.Status != FaultStatus.Resolved);
        else if (Enum.TryParse<FaultStatus>(q.Status, true, out var st))
            query = query.Where(m => m.Status == st);
        var total = await query.CountAsync(ct);
        var page = await query.OrderBy(m => m.Status == FaultStatus.Resolved).ThenByDescending(m => m.ReportedAt)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var names = await users.GetNamesAsync(page.Where(m => m.CreatedBy is not null).Select(m => m.CreatedBy!.Value), ct);
        return new PagedResult<MaintenanceLogDto>(page.Select(m => Map(m, names)).ToList(), q.SafePage, q.SafePageSize, total);
    }

    public async Task<MaintenanceLogDto> ReportAsync(ReportFaultRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        Dispenser? pump = null;
        if (r.DispenserId is { } did)
        {
            pump = await db.Dispensers.FirstOrDefaultAsync(d => d.Id == did && d.BranchId == r.BranchId, ct)
                ?? throw new BusinessRuleException("That pump is not at this branch.");
        }
        if (r.TankId is { } tid && !await db.Tanks.AnyAsync(t => t.Id == tid && t.BranchId == r.BranchId, ct))
            throw new BusinessRuleException("That tank is not at this branch.");

        var log = new MaintenanceLog
        {
            BranchId = r.BranchId, DispenserId = r.DispenserId, TankId = r.TankId, Title = r.Title.Trim(),
            Description = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim(), Severity = r.Severity,
            PumpOutOfService = r.PumpOutOfService && pump is not null, ReportedAt = clock.GetUtcNow().UtcDateTime,
        };
        if (log.PumpOutOfService) pump!.Status = DispenserStatus.Maintenance;
        db.MaintenanceLogs.Add(log);
        await db.SaveChangesAsync(ct);
        return await GetAsync(log.Id, ct);
    }

    public async Task<MaintenanceLogDto> UpdateAsync(Guid id, UpdateFaultRequest r, CancellationToken ct = default)
    {
        var log = await db.MaintenanceLogs.FirstOrDefaultAsync(m => m.Id == id, ct) ?? throw new NotFoundException("Fault", id);
        await access.EnsureAccessAsync(log.BranchId, ct);

        var resolving = r.Status == FaultStatus.Resolved && log.Status != FaultStatus.Resolved;
        var reopening = r.Status != FaultStatus.Resolved && log.Status == FaultStatus.Resolved;
        log.Status = r.Status;
        log.Severity = r.Severity;
        log.Resolution = string.IsNullOrWhiteSpace(r.Resolution) ? null : r.Resolution.Trim();
        log.Vendor = string.IsNullOrWhiteSpace(r.Vendor) ? null : r.Vendor.Trim();
        log.Cost = r.Cost is { } c ? Vat.Money(c) : null;
        if (resolving) log.ResolvedAt = clock.GetUtcNow().UtcDateTime;
        if (reopening) log.ResolvedAt = null;

        if (log.PumpOutOfService && log.DispenserId is { } did)
        {
            var pump = await db.Dispensers.FirstAsync(d => d.Id == did, ct);
            if (reopening) pump.Status = DispenserStatus.Maintenance;
            if (resolving)
            {
                // Back in service only when no other open fault holds this pump.
                var otherOpen = await db.MaintenanceLogs.AnyAsync(m => m.Id != log.Id && m.DispenserId == did
                    && m.PumpOutOfService && m.Status != FaultStatus.Resolved, ct);
                if (!otherOpen) pump.Status = DispenserStatus.Idle;
            }
        }
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task<MaintenanceLogDto> GetAsync(Guid id, CancellationToken ct)
    {
        var m = await db.MaintenanceLogs.AsNoTracking().Include(x => x.Dispenser).Include(x => x.Tank).FirstAsync(x => x.Id == id, ct);
        var names = await users.GetNamesAsync(m.CreatedBy is { } by ? [by] : [], ct);
        return Map(m, names);
    }

    private static MaintenanceLogDto Map(MaintenanceLog m, IReadOnlyDictionary<Guid, string> names) => new(
        m.Id, m.BranchId, m.DispenserId, m.Dispenser?.Number, m.TankId, m.Tank?.Number, m.Title, m.Description, m.Severity,
        m.Status, m.PumpOutOfService, m.ReportedAt, m.CreatedBy is { } by ? names.GetValueOrDefault(by, "—") : "—",
        m.ResolvedAt, m.Resolution, m.Vendor, m.Cost);
}
