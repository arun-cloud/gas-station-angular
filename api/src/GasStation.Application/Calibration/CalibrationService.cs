using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Calibration;

public sealed class CalibrationService(IAppDbContext db, IBranchAccessService access, TimeProvider clock) : ICalibrationService
{
    private const int DueSoonDays = 14;

    public async Task<PagedResult<CalibrationDto>> ListAsync(CalibrationQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var query = Records().AsNoTracking().Where(c => c.Nozzle!.Dispenser!.BranchId == q.BranchId);
        if (q.NozzleId is not null) query = query.Where(c => c.NozzleId == q.NozzleId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(c => c.CalibratedAt)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        return new PagedResult<CalibrationDto>(items.Select(Map).ToList(), q.SafePage, q.SafePageSize, total);
    }

    public async Task<IReadOnlyList<CalibrationDueDto>> DueAsync(Guid branchId, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var nozzles = await db.Nozzles.AsNoTracking()
            .Include(n => n.Dispenser).Include(n => n.Tank).ThenInclude(t => t!.FuelProduct)
            .Where(n => n.IsActive && n.Dispenser!.IsActive && n.Dispenser.BranchId == branchId)
            .ToListAsync(ct);
        var ids = nozzles.Select(n => n.Id).ToList();
        var latest = (await db.CalibrationRecords.AsNoTracking().Where(c => ids.Contains(c.NozzleId)).ToListAsync(ct))
            .GroupBy(c => c.NozzleId).ToDictionary(g => g.Key, g => g.MaxBy(c => c.CalibratedAt)!);

        return nozzles
            .Select(n =>
            {
                latest.TryGetValue(n.Id, out var last);
                var state = last?.NextDueOn is not { } due ? (last is null ? CalibrationDueState.Never : CalibrationDueState.Ok)
                    : due < today ? CalibrationDueState.Overdue
                    : due <= today.AddDays(DueSoonDays) ? CalibrationDueState.DueSoon
                    : CalibrationDueState.Ok;
                if (last?.Result == CalibrationResult.Fail) state = CalibrationDueState.Overdue;
                return new CalibrationDueDto(n.Id, n.Dispenser!.Number, n.Number, n.Tank!.FuelProduct!.ToDto(),
                    last?.CalibratedAt, last?.Result, last?.NextDueOn, state);
            })
            .OrderBy(d => d.State).ThenBy(d => d.DispenserNumber).ThenBy(d => d.NozzleNumber)
            .ToList();
    }

    public async Task<CalibrationDto> RecordAsync(RecordCalibrationRequest r, CancellationToken ct = default)
    {
        var nozzle = await db.Nozzles.Include(n => n.Dispenser).FirstOrDefaultAsync(n => n.Id == r.NozzleId, ct)
            ?? throw new NotFoundException("Nozzle", r.NozzleId);
        await access.EnsureAccessAsync(nozzle.Dispenser!.BranchId, ct);

        var at = r.CalibratedAt.ToUniversalTime();
        if (at > clock.GetUtcNow().UtcDateTime.AddMinutes(5)) throw new BusinessRuleException("A calibration cannot be in the future.");

        var settings = await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct);
        var tolerance = settings?.CalibrationTolerancePercent ?? 0.5m;
        var interval = settings?.CalibrationIntervalDays ?? 180;
        var variance = decimal.Round((r.MeterVolume - r.MeasuredVolume) / r.MeasuredVolume * 100m, 3);

        var record = new CalibrationRecord
        {
            NozzleId = nozzle.Id, CalibratedAt = at, MeterVolume = r.MeterVolume, MeasuredVolume = r.MeasuredVolume,
            VariancePercent = variance, TolerancePercent = tolerance,
            Result = Math.Abs(variance) <= tolerance ? CalibrationResult.Pass : CalibrationResult.Fail,
            PerformedBy = r.PerformedBy?.Trim(), CertificateNumber = r.CertificateNumber?.Trim(), Notes = r.Notes?.Trim(),
            NextDueOn = r.NextDueOn ?? DateOnly.FromDateTime(at).AddDays(interval),
        };
        db.CalibrationRecords.Add(record);
        await db.SaveChangesAsync(ct);
        return Map(await Records().AsNoTracking().FirstAsync(c => c.Id == record.Id, ct));
    }

    private IQueryable<CalibrationRecord> Records() =>
        db.CalibrationRecords.Include(c => c.Nozzle).ThenInclude(n => n!.Dispenser)
            .Include(c => c.Nozzle).ThenInclude(n => n!.Tank).ThenInclude(t => t!.FuelProduct);

    private static CalibrationDto Map(CalibrationRecord c) => new(
        c.Id, c.NozzleId, c.Nozzle!.Dispenser!.Number, c.Nozzle.Number, c.Nozzle.Tank!.FuelProduct!.ToDto(),
        DateTime.SpecifyKind(c.CalibratedAt, DateTimeKind.Utc), c.MeterVolume, c.MeasuredVolume, c.VariancePercent,
        c.TolerancePercent, c.Result, c.PerformedBy, c.CertificateNumber, c.NextDueOn, c.Notes);
}
