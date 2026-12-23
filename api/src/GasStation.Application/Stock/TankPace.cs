using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Stock;

/// <summary>How fast each tank sells and how long its fuel lasts. No access check: callers check, or are background jobs.</summary>
public static class TankPace
{
    /// <summary>Sales history used for the days-left forecast.</summary>
    public const int WindowDays = 28;
    /// <summary>Fewer days of sales than this and the forecast is shown as a rough guide only.</summary>
    public const int MinimumDays = 7;

    public static async Task<IReadOnlyList<TankOutlookDto>> LoadAsync(IAppDbContext db, Guid branchId, DateTime now, CancellationToken ct)
    {
        var since = now.AddDays(-WindowDays);
        var tanks = await db.Tanks.AsNoTracking().Where(t => t.BranchId == branchId && t.IsActive).OrderBy(t => t.Number).ToListAsync(ct);
        var tankIds = tanks.Select(t => t.Id).ToList();
        var till = await (
            from l in db.SaleInvoiceLines.AsNoTracking()
            join i in db.SaleInvoices.AsNoTracking() on l.InvoiceId equals i.Id
            where tankIds.Contains(l.TankId) && i.Status == InvoiceStatus.Completed && i.IssuedAt >= since
            select new { l.TankId, l.Quantity, i.IssuedAt }).ToListAsync(ct);
        // Meter sales are booked when the shift closes but were sold from the moment it opened.
        var meter = await (
            from m in db.MeterSales.AsNoTracking()
            join s in db.Shifts.AsNoTracking() on m.ShiftId equals s.Id
            where tankIds.Contains(m.TankId) && m.SoldAt >= since
            select new { m.TankId, m.Quantity, s.OpenedAt, m.SoldAt }).ToListAsync(ct);
        var sales = till.Select(t => (t.TankId, t.Quantity, From: t.IssuedAt, To: now))
            .Concat(meter.Select(m => (m.TankId, m.Quantity, From: m.OpenedAt, To: m.SoldAt))).ToList();
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var today = BusinessDay.Of(now, settings.TimeZone, settings.BusinessDayCutoff);

        return tanks.Select(t =>
        {
            var mine = sales.Where(s => s.TankId == t.Id).ToList();
            var starting = t.StartingDailyLitres is > 0 ? t.StartingDailyLitres : null;
            if (mine.Count == 0 && starting is null) return new TankOutlookDto(t.Id, t.Number, t.CurrentLevel, t.MinLevel, 0, 0, false, null, null, null);

            // Average over the days since the first sale in the window, so a new tank is not diluted by empty days.
            // The running shift's litres are not booked yet, so its hours do not count until a whole day has passed without a sale.
            var span = 0m;
            if (mine.Count > 0)
            {
                var last = mine.Max(s => s.To);
                var end = now - last < TimeSpan.FromDays(1) ? last : now;
                span = Math.Max(1m, (decimal)(end - mine.Min(s => s.From)).TotalDays);
            }
            var days = (int)Math.Ceiling(span);
            if (mine.Any(s => s.To == now)) span = days; // sale by sale: whole days, as today is part of the pace
            var litres = mine.Sum(s => s.Quantity);
            var perDay = decimal.Round(starting is { } usual && span < MinimumDays
                ? (litres + usual * (MinimumDays - span)) / MinimumDays
                : litres / span, 1);
            decimal? toReorder = perDay > 0 ? decimal.Round(Math.Max(0, t.CurrentLevel - t.MinLevel) / perDay, 1) : null;
            decimal? toEmpty = perDay > 0 ? decimal.Round(Math.Max(0, t.CurrentLevel) / perDay, 1) : null;
            DateOnly? reorderBy = toReorder is { } d ? today.AddDays((int)Math.Floor(d)) : null;
            return new TankOutlookDto(t.Id, t.Number, t.CurrentLevel, t.MinLevel, perDay, days, days >= MinimumDays, toReorder, toEmpty, reorderBy);
        }).ToList();
    }
}
