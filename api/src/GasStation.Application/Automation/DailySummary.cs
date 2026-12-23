using GasStation.Application.Common;
using GasStation.Application.Insights;
using GasStation.Application.Sales;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Automation;

/// <summary>Figures of one day, or the average or total of several. Profit is null when a fuel sold has no priced delivery.</summary>
public sealed record SummaryFigures(
    decimal Takings, decimal Card, decimal Cash, decimal Litres, IReadOnlyList<decimal> LitresByFuel, decimal? FuelProfit, decimal Expenses);

public sealed record SummaryDay(DateOnly Day, decimal Takings);
public sealed record SummaryFuel(string Name, string? NameAr, decimal Closing);
/// <summary>Times are local. Money is null while the shift is open.</summary>
public sealed record SummaryShift(
    int Number, DateTime OpenedAt, DateTime? ClosedAt, decimal Litres, decimal Takings, decimal Card, decimal? CashDue, decimal? CashCounted, decimal? Difference);
public sealed record SummaryPump(int Number, decimal Litres);
public sealed record SummaryBill(string Supplier, string? SupplierAr, DateOnly DueDate, decimal Amount, bool Overdue);

/// <param name="Average">Average of the days with sales in the four weeks before; null with fewer than three.</param>
/// <param name="Plan">What to order now. Null for older days, where today's stock and bills would mislead.</param>
/// <param name="Bills">Unpaid supplier bills, soonest first. Empty for older days.</param>
public sealed record DailySummary(
    string BranchName, string? BranchNameAr, Guid BranchId, DateOnly Day, string Currency, bool ShiftOpen, int ShiftsClosed,
    SummaryFigures Figures, SummaryFigures? Previous, SummaryFigures? Average, int AverageDays, SummaryFigures Month,
    decimal? MonthTarget, decimal? MonthProjection, IReadOnlyList<SummaryDay> Recent, IReadOnlyList<SummaryFuel> Fuels,
    IReadOnlyList<SummaryShift> Shifts, IReadOnlyList<SummaryPump> Pumps, decimal Safe, decimal Bank, decimal CashTolerance,
    FuelOrderPlanDto? Plan, decimal? Owed, IReadOnlyList<SummaryBill> Bills);

/// <summary>Everything the morning email and the daily performance PDF show.</summary>
public sealed class DailySummaryService(IAppDbContext db, IDailyReportService daily, IFuelOrderService orders, TimeProvider clock) : IDailySummaryService
{
    public const int AverageWindowDays = 28;
    public const int MinimumAverageDays = 3;
    public const int RecentDays = 9;

    public async Task<DailySummary> BuildAsync(Guid branchId, DateOnly day, CancellationToken ct = default)
    {
        var branch = await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == branchId, ct) ?? throw new NotFoundException("Branch", branchId);
        var set = await db.BranchAutomations.AsNoTracking().FirstOrDefaultAsync(a => a.BranchId == branchId, ct);
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var today = BusinessDay.Of(clock.GetUtcNow().UtcDateTime, settings.TimeZone, settings.BusinessDayCutoff);
        if (day > today) throw new BusinessRuleException("This day has not started yet.");

        var monthStart = new DateOnly(day.Year, day.Month, 1);
        var windowStart = day.AddDays(-AverageWindowDays);
        var from = monthStart < windowStart ? monthStart : windowStart;
        var report = await daily.BuildAsync(new ReportQuery { BranchId = branchId, From = from, To = day }, ct);
        var rows = report.Days.ToDictionary(d => d.Day);

        var invoices = await db.SaleInvoices.AsNoTracking().Include(i => i.Lines).Include(i => i.Payments)
            .Where(i => i.BranchId == branchId && i.BusinessDay >= from && i.BusinessDay <= day && i.Status == InvoiceStatus.Completed).ToListAsync(ct);
        var meter = (await MeterSalesQueries.LoadAsync(db, branchId, from, day, ct)).Lines;
        var net = invoices.Select(i => (Day: i.BusinessDay, Net: i.NetTotal)).Concat(meter.Select(m => (Day: m.BusinessDay, Net: m.NetAmount)))
            .GroupBy(x => x.Day).ToDictionary(g => g.Key, g => g.Sum(x => x.Net));
        var cost = await ReportService.UnitCostsAsync(db, branchId, from, day, ct);

        SummaryFigures Of(DailyRowDto r)
        {
            var sold = report.Fuels.Select(f => r.Fuels.Single(x => x.FuelProductId == f.Id)).ToList();
            var priced = sold.All(f => f.Sold == 0 || cost.GetValueOrDefault(f.FuelProductId) is not null);
            decimal? profit = priced ? Vat.Money(net.GetValueOrDefault(r.Day) - sold.Sum(f => f.Sold * (cost.GetValueOrDefault(f.FuelProductId) ?? 0))) : null;
            return new SummaryFigures(r.Sales, r.Card, r.Cash, r.Litres, sold.Select(f => f.Sold).ToList(), profit, r.Expenses);
        }
        static SummaryFigures Combine(IReadOnlyList<SummaryFigures> all, int fuels, decimal divisor) => new(
            Vat.Money(all.Sum(f => f.Takings) / divisor), Vat.Money(all.Sum(f => f.Card) / divisor), Vat.Money(all.Sum(f => f.Cash) / divisor),
            Vat.Litres(all.Sum(f => f.Litres) / divisor), Enumerable.Range(0, fuels).Select(i => Vat.Litres(all.Sum(f => f.LitresByFuel[i]) / divisor)).ToList(),
            all.All(f => f.FuelProfit is not null) ? Vat.Money(all.Sum(f => f.FuelProfit!.Value) / divisor) : null, Vat.Money(all.Sum(f => f.Expenses) / divisor));

        var row = rows[day];
        var trading = rows.Values.Where(r => r.Day >= windowStart && r.Day < day && r.Sales > 0).Select(Of).ToList();
        var average = trading.Count >= MinimumAverageDays ? Combine(trading, report.Fuels.Count, trading.Count) : null;
        var month = Combine(rows.Values.Where(r => r.Day >= monthStart).Select(Of).ToList(), report.Fuels.Count, 1m);
        var daysLeft = DateTime.DaysInMonth(day.Year, day.Month) - day.Day;
        decimal? projection = average is null ? null : Vat.Money(month.Takings + average.Takings * daysLeft);
        // Start the chart at the first day with sales, so a new branch has no row of empty columns.
        var recent = rows.Values.Where(r => r.Day > day.AddDays(-RecentDays)).OrderBy(r => r.Day).SkipWhile(r => r.Sales == 0 && r.Day < day)
            .Select(r => new SummaryDay(r.Day, r.Sales)).ToList();

        var tz = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone);
        DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz);
        var shifts = (await db.Shifts.AsNoTracking().Where(s => s.BranchId == branchId && s.BusinessDay == day).OrderBy(s => s.Number).ToListAsync(ct))
            .Select(s =>
            {
                var till = invoices.Where(i => i.ShiftId == s.Id).ToList();
                var pumps = meter.Where(m => m.ShiftId == s.Id).ToList();
                var takings = till.Sum(i => i.GrandTotal) + pumps.Sum(m => m.Total);
                var card = till.SelectMany(i => i.Payments).Where(p => p.Method != Shifts.PaymentMethods.Cash).Sum(p => p.Amount) + (s.MeterCardAmount ?? 0);
                return new SummaryShift(s.Number, Local(s.OpenedAt), s.ClosedAt is { } c ? Local(c) : null,
                    till.SelectMany(i => i.Lines).Sum(l => l.Quantity) + pumps.Sum(m => m.Quantity), takings, card, s.ExpectedCash, s.CountedCash, s.CashVariance);
            }).ToList();

        var byNozzle = invoices.Where(i => i.BusinessDay == day).SelectMany(i => i.Lines).Select(l => (l.NozzleId, l.Quantity))
            .Concat(meter.Where(m => m.BusinessDay == day).Select(m => (m.NozzleId, m.Quantity))).ToList();
        var nozzleIds = byNozzle.Select(n => n.NozzleId).Distinct().ToList();
        var pumpOf = await (from n in db.Nozzles.AsNoTracking() join d in db.Dispensers.AsNoTracking() on n.DispenserId equals d.Id
                            where nozzleIds.Contains(n.Id) select new { n.Id, d.Number }).ToDictionaryAsync(x => x.Id, x => x.Number, ct);
        var pumpList = byNozzle.GroupBy(n => pumpOf[n.NozzleId]).Select(g => new SummaryPump(g.Key, g.Sum(x => x.Quantity))).OrderBy(p => p.Number).ToList();

        // Stock, orders and unpaid bills are only known as they are now.
        var current = day >= today.AddDays(-1);
        var plan = current ? await orders.BuildAsync(branchId, ct) : null;
        var bills = !current ? [] : (await db.SupplierInvoices.AsNoTracking().Include(i => i.Supplier)
                .Where(i => i.BranchId == branchId && (i.Status == SupplierInvoiceStatus.Unpaid || i.Status == SupplierInvoiceStatus.PartiallyPaid)).ToListAsync(ct))
            .OrderBy(i => i.DueDate).ThenBy(i => i.InvoiceNumber)
            .Select(i => new SummaryBill(i.Supplier!.Name, i.Supplier.NameAr, i.DueDate, i.Total - i.PaidAmount, i.DueDate < today)).ToList();

        return new DailySummary(
            branch.Name, branch.NameAr, branch.Id, day, settings.Currency, shifts.Any(s => s.ClosedAt is null), shifts.Count(s => s.ClosedAt is not null),
            Of(row), rows.TryGetValue(day.AddDays(-1), out var before) && before.Sales > 0 ? Of(before) : null, average, trading.Count, month,
            set?.MonthTarget, projection, recent,
            report.Fuels.Select(f => new SummaryFuel(f.Name, f.NameAr, row.Fuels.Single(x => x.FuelProductId == f.Id).Closing)).ToList(),
            shifts, pumpList, row.SafeClosing, row.BankClosing, settings.CashVarianceTolerance, plan, current ? bills.Sum(b => b.Amount) : null, bills);
    }
}
