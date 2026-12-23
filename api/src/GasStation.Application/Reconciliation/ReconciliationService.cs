using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Sales;
using GasStation.Domain.Entities;
using GasStation.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Reconciliation;

/// <summary>
/// Wet stock (dip to dip: opening + delivered − sold = expected, against the closing dip) and the business-day
/// reconciliation that a manager reviews and closes.
/// </summary>
public sealed class ReconciliationService(
    IAppDbContext db, IBranchAccessService access, ICurrentUser user, ISalesService sales, IUserDirectory users,
    TimeProvider clock) : IReconciliationService
{
    public async Task<IReadOnlyList<WetStockPeriodDto>> WetStockAsync(Guid branchId, Guid? tankId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        if (to < from) throw new BusinessRuleException("The end date is before the start date.");
        if (to.DayNumber - from.DayNumber > 366) throw new BusinessRuleException("Choose a range of one year or less.");
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var start = BusinessDay.Window(from, settings.TimeZone, settings.BusinessDayCutoff).StartUtc;
        var end = BusinessDay.Window(to, settings.TimeZone, settings.BusinessDayCutoff).EndUtc;
        return await PeriodsAsync(branchId, tankId, start, end, settings.WetStockTolerancePercent, ct);
    }

    public async Task<IReadOnlyList<WetStockPeriodDto>> WetStockForSystemAsync(Guid branchId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        return await PeriodsAsync(branchId, null, fromUtc, toUtc, settings.WetStockTolerancePercent, ct);
    }

    public async Task<DayReconciliationDto> DayAsync(Guid branchId, DateOnly? day, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var d = day ?? BusinessDay.Of(clock.GetUtcNow().UtcDateTime, settings.TimeZone, settings.BusinessDayCutoff);
        var (start, end) = BusinessDay.Window(d, settings.TimeZone, settings.BusinessDayCutoff);

        var summary = await sales.SummaryAsync(branchId, d, d, ct);
        var shifts = await db.Shifts.AsNoTracking().Include(s => s.Readings)
            .Where(s => s.BranchId == branchId && s.BusinessDay == d).OrderBy(s => s.Number).ToListAsync(ct);
        var shiftRows = shifts.Select(s => new DayShiftDto(
            s.Id, s.Number, s.Status, s.ExpectedCash, s.CountedCash, s.CashVariance,
            s.Readings.Sum(r => r.MeterLitres ?? 0), s.Readings.Sum(r => r.InvoicedLitres ?? 0))).ToList();
        var closed = shifts.Where(s => s.Status == ShiftStatus.Closed).ToList();
        var meter = shiftRows.Where(s => s.Status == ShiftStatus.Closed).Sum(s => s.MeterLitres);
        var invoiced = shiftRows.Where(s => s.Status == ShiftStatus.Closed).Sum(s => s.InvoicedLitres);

        var deliveries = await db.FuelDeliveries.AsNoTracking()
            .Where(x => x.BranchId == branchId && x.DeliveredAt >= start && x.DeliveredAt < end).Select(x => x.ReceivedLitres).ToListAsync(ct);
        var banked = -(await db.CashMovements.AsNoTracking()
            .Where(m => m.BranchId == branchId && m.Kind == CashMovementKind.BankDeposit && m.OccurredAt >= start && m.OccurredAt < end)
            .Select(m => m.Amount).ToListAsync(ct)).Sum();
        var wet = await PeriodsAsync(branchId, null, start, end, settings.WetStockTolerancePercent, ct);

        var close = await db.DayCloses.AsNoTracking().FirstOrDefaultAsync(x => x.BranchId == branchId && x.BusinessDay == d, ct);
        string? closedBy = null;
        if (close is not null) closedBy = (await users.GetNamesAsync([close.ClosedBy], ct)).GetValueOrDefault(close.ClosedBy, "—");

        var today = BusinessDay.Of(clock.GetUtcNow().UtcDateTime, settings.TimeZone, settings.BusinessDayCutoff);
        var blockers = new List<string>();
        if (close is null)
        {
            if (shifts.Any(s => s.Status == ShiftStatus.Open)) blockers.Add("OpenShift");
            if (d > today) blockers.Add("FutureDay");
        }

        return new DayReconciliationDto(
            branchId, d, close is not null, close?.ClosedAt, closedBy, close?.Notes, summary, shiftRows,
            meter, invoiced, meter - invoiced,
            closed.Sum(s => s.ExpectedCash ?? 0), closed.Sum(s => s.CountedCash ?? 0), closed.Sum(s => s.CashVariance ?? 0), banked,
            deliveries.Sum(), deliveries.Count, wet, blockers, settings.WetStockTolerancePercent);
    }

    public async Task<DayReconciliationDto> CloseDayAsync(CloseDayRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        var userId = user.UserId ?? throw new UnauthorizedException("Sign in to close a day.");
        var day = await DayAsync(r.BranchId, r.BusinessDay, ct);
        if (day.IsClosed) throw new ConflictException("This business day is already closed.");
        if (day.Blockers.Contains("OpenShift")) throw new BusinessRuleException("Close every shift of this day first.");
        if (day.Blockers.Contains("FutureDay")) throw new BusinessRuleException("A day can only be closed once it has started.");

        db.DayCloses.Add(new DayClose
        {
            BranchId = r.BranchId, BusinessDay = r.BusinessDay, ClosedAt = clock.GetUtcNow().UtcDateTime, ClosedBy = userId,
            InvoiceCount = day.Sales.Totals.Count, SalesTotal = day.Sales.Totals.Total, SalesLitres = day.Sales.Totals.Litres,
            MeterLitres = day.MeterLitres, CashVariance = day.CashVariance,
            Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim(),
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new ConflictException("This business day is already closed.");
        }
        return await DayAsync(r.BranchId, r.BusinessDay, ct);
    }

    public async Task<PagedResult<DayCloseListItemDto>> ClosedDaysAsync(Guid branchId, PageQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var query = db.DayCloses.AsNoTracking().Where(d => d.BranchId == branchId);
        var total = await query.CountAsync(ct);
        var page = await query.OrderByDescending(d => d.BusinessDay).Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var names = await users.GetNamesAsync(page.Select(d => d.ClosedBy), ct);
        return new PagedResult<DayCloseListItemDto>(page.Select(d => new DayCloseListItemDto(
            d.BusinessDay, d.ClosedAt, names.GetValueOrDefault(d.ClosedBy, "—"), d.InvoiceCount, d.SalesTotal, d.CashVariance)).ToList(),
            q.SafePage, q.SafePageSize, total);
    }

    /// <summary>Dip-to-dip periods whose closing dip falls in [start, end).</summary>
    private async Task<IReadOnlyList<WetStockPeriodDto>> PeriodsAsync(Guid branchId, Guid? tankId, DateTime start, DateTime end, decimal tolerance, CancellationToken ct)
    {
        var dipQuery = db.TankDips.AsNoTracking().Include(d => d.Tank).ThenInclude(t => t!.FuelProduct)
            .Where(d => d.BranchId == branchId && d.MeasuredAt < end);
        if (tankId is not null) dipQuery = dipQuery.Where(d => d.TankId == tankId);
        var dips = await dipQuery.OrderBy(d => d.MeasuredAt).ToListAsync(ct);

        var pairs = dips.GroupBy(d => d.TankId)
            .SelectMany(g => g.Zip(g.Skip(1), (a, b) => (Open: a, Close: b)))
            .Where(p => p.Close.MeasuredAt >= start)
            .ToList();
        if (pairs.Count == 0) return [];

        var tankIds = pairs.Select(p => p.Open.TankId).Distinct().ToList();
        var earliest = pairs.Min(p => p.Open.MeasuredAt);
        var sold = await db.SaleInvoiceLines.AsNoTracking()
            .Where(l => tankIds.Contains(l.TankId))
            .Join(db.SaleInvoices.AsNoTracking().Where(i => i.Status == InvoiceStatus.Completed && i.IssuedAt > earliest && i.IssuedAt < end),
                l => l.InvoiceId, i => i.Id, (l, i) => new { l.TankId, i.IssuedAt, l.Quantity })
            .ToListAsync(ct);
        sold.AddRange((await db.MeterSales.AsNoTracking()
                .Where(m => tankIds.Contains(m.TankId) && m.SoldAt > earliest && m.SoldAt < end).ToListAsync(ct))
            .Select(m => new { m.TankId, IssuedAt = m.SoldAt, m.Quantity }));
        var delivered = await db.FuelDeliveries.AsNoTracking()
            .Where(d => tankIds.Contains(d.TankId) && d.DeliveredAt > earliest && d.DeliveredAt < end)
            .Select(d => new { d.TankId, d.DeliveredAt, d.ReceivedLitres }).ToListAsync(ct);

        return pairs.Select(p =>
        {
            var (a, b) = p;
            var soldL = sold.Where(x => x.TankId == a.TankId && x.IssuedAt > a.MeasuredAt && x.IssuedAt <= b.MeasuredAt).Sum(x => x.Quantity);
            var inL = delivered.Where(x => x.TankId == a.TankId && x.DeliveredAt > a.MeasuredAt && x.DeliveredAt <= b.MeasuredAt).Sum(x => x.ReceivedLitres);
            var expected = a.MeasuredLitres + inL - soldL;
            var variance = b.MeasuredLitres - expected;
            decimal? pct = soldL > 0 ? decimal.Round(variance / soldL * 100m, 2) : null;
            var flag = pct is null || Math.Abs(pct.Value) <= tolerance ? StockFlag.Ok : variance < 0 ? StockFlag.Loss : StockFlag.Gain;
            return new WetStockPeriodDto(a.TankId, a.Tank!.Number, a.Tank.FuelProduct!.ToDto(), a.MeasuredAt, b.MeasuredAt,
                a.MeasuredLitres, inL, soldL, expected, b.MeasuredLitres, variance, pct, b.WaterLitres, flag);
        }).OrderBy(p => p.TankNumber).ThenBy(p => p.To).ToList();
    }
}
