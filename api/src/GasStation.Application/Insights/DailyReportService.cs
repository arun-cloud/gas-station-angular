using GasStation.Application.Common;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Insights;

/// <summary>
/// One row per business day: litres, sales, money and balances. Past stock is not stored, so it is worked back from each
/// tank's level now. Money and litres booked by a shift count on the shift's business day, also when a night shift closes the next morning.
/// </summary>
public sealed class DailyReportService(IAppDbContext db, IBranchAccessService access, TimeProvider clock) : IDailyReportService
{
    private static readonly HashSet<CashMovementKind> ShiftCash = [CashMovementKind.FloatIssued, CashMovementKind.Drop, CashMovementKind.ShiftHandover];

    public async Task<DailyReportDto> GetAsync(ReportQuery q, CancellationToken ct = default)
    {
        await ReportService.CheckAsync(access, q, ct);
        return await BuildAsync(q, ct);
    }

    public async Task<DailyReportDto> BuildAsync(ReportQuery q, CancellationToken ct = default)
    {
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        DateOnly DayOf(DateTime utc) => BusinessDay.Of(utc, settings.TimeZone, settings.BusinessDayCutoff);
        var today = DayOf(clock.GetUtcNow().UtcDateTime);
        var to = q.To < today ? q.To : today;
        var startUtc = BusinessDay.Window(q.From, settings.TimeZone, settings.BusinessDayCutoff).StartUtc;

        var shifts = await db.Shifts.AsNoTracking().Where(s => s.BranchId == q.BranchId)
            .Select(s => new { s.Id, s.BusinessDay, s.Status, s.CashVariance }).ToListAsync(ct);
        var shiftDay = shifts.ToDictionary(s => s.Id, s => s.BusinessDay);
        DateOnly BookDay(Guid? shiftId, DateTime at) => shiftId is { } id && shiftDay.TryGetValue(id, out var d) ? d : DayOf(at);

        // Sales up to today, not only to the range end: stock is worked back from the level now.
        var invoices = await db.SaleInvoices.AsNoTracking().Include(i => i.Lines).Include(i => i.Payments)
            .Where(i => i.BranchId == q.BranchId && i.BusinessDay >= q.From && i.Status == InvoiceStatus.Completed).ToListAsync(ct);
        var meter = await MeterSalesQueries.LoadAsync(db, q.BranchId, q.From, DateOnly.MaxValue, ct);
        var lines = invoices.SelectMany(i => i.Lines.Select(l => (Day: i.BusinessDay, l.TankId, l.FuelProductId, l.Quantity, Total: l.LineTotal)))
            .Concat(meter.Lines.Select(m => (Day: m.BusinessDay, m.TankId, m.FuelProductId, m.Quantity, m.Total))).ToList();
        var payments = invoices.SelectMany(i => i.Payments.Select(p => (Day: i.BusinessDay, p.Method, p.Amount))).Concat(meter.Payments).ToList();

        var tanks = await db.Tanks.AsNoTracking().Include(t => t.FuelProduct).Where(t => t.BranchId == q.BranchId && t.IsActive).ToListAsync(ct);
        var tankIds = tanks.Select(t => t.Id).ToHashSet();
        var deliveries = (await db.FuelDeliveries.AsNoTracking().Where(d => d.BranchId == q.BranchId && d.DeliveredAt >= startUtc)
            .Select(d => new { d.TankId, d.DeliveredAt, d.ReceivedLitres }).ToListAsync(ct))
            .Where(d => tankIds.Contains(d.TankId)).Select(d => (Day: DayOf(d.DeliveredAt), d.TankId, Litres: d.ReceivedLitres)).ToList();
        var resets = (await db.TankDips.AsNoTracking().Where(d => d.BranchId == q.BranchId && d.BookAdjusted && d.MeasuredAt >= startUtc)
            .Select(d => new { d.TankId, d.MeasuredAt, d.MeasuredLitres, d.BookLitres }).ToListAsync(ct))
            .Where(d => tankIds.Contains(d.TankId)).Select(d => (Day: DayOf(d.MeasuredAt), d.TankId, Litres: d.MeasuredLitres - d.BookLitres)).ToList();

        // Whole ledgers, summed in memory like the other balances (SQLite cannot sum decimals in SQL).
        var safe = (await db.CashMovements.AsNoTracking().Where(m => m.BranchId == q.BranchId)
            .Select(m => new { m.ShiftId, m.OccurredAt, m.Kind, m.Amount }).ToListAsync(ct))
            .Select(m => (Day: BookDay(m.ShiftId, m.OccurredAt), m.Kind, m.Amount)).ToList();
        var bank = (await db.BankEntries.AsNoTracking().Where(e => e.BranchId == q.BranchId)
            .Select(e => new { e.ShiftId, e.OccurredAt, e.Kind, e.Amount }).ToListAsync(ct))
            .Select(e => (Day: BookDay(e.ShiftId, e.OccurredAt), e.Kind, e.Amount)).ToList();
        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.BranchId == q.BranchId && !e.IsVoided && e.ExpenseDate >= q.From && e.ExpenseDate <= to)
            .Select(e => new { e.ExpenseDate, e.Total }).ToListAsync(ct);

        var fuels = tanks.GroupBy(t => t.FuelProductId).Select(g => (Fuel: g.First().FuelProduct!, Level: g.Sum(t => t.CurrentLevel), Tanks: g.Select(t => t.Id).ToHashSet()))
            .OrderBy(f => f.Fuel.SortOrder).ThenBy(f => f.Fuel.Code).ToList();

        var rows = new List<DailyRowDto>();
        for (var d = q.From; d <= to; d = d.AddDays(1))
        {
            var stock = fuels.Select(f =>
            {
                decimal Moved(Func<DateOnly, bool> on) =>
                    deliveries.Where(x => on(x.Day) && f.Tanks.Contains(x.TankId)).Sum(x => x.Litres)
                    + resets.Where(x => on(x.Day) && f.Tanks.Contains(x.TankId)).Sum(x => x.Litres)
                    - lines.Where(x => on(x.Day) && f.Tanks.Contains(x.TankId)).Sum(x => x.Quantity);
                var closing = f.Level - Moved(x => x > d);
                return new DailyFuelDto(f.Fuel.Id, closing - Moved(x => x == d),
                    deliveries.Where(x => x.Day == d && f.Tanks.Contains(x.TankId)).Sum(x => x.Litres),
                    lines.Where(x => x.Day == d && f.Tanks.Contains(x.TankId)).Sum(x => x.Quantity),
                    resets.Where(x => x.Day == d && f.Tanks.Contains(x.TankId)).Sum(x => x.Litres), closing);
            }).ToList();

            var sold = lines.Where(l => l.Day == d).ToList();
            var cash = payments.Where(p => p.Day == d && p.Method == PaymentMethods.Cash).Sum(p => p.Amount);
            var total = sold.Sum(l => l.Total);
            var safeDay = safe.Where(m => m.Day == d).ToList();
            var bankDay = bank.Where(e => e.Day == d).ToList();
            var safeEnd = safe.Where(m => m.Day <= d).Sum(m => m.Amount);
            var bankEnd = bank.Where(e => e.Day <= d).Sum(e => e.Amount);
            // Deposits and withdrawals sit in both books and cancel out here; a reversal undoes an expense that is no longer listed.
            var other = safeDay.Where(m => !ShiftCash.Contains(m.Kind) && m.Kind is not (CashMovementKind.Expense or CashMovementKind.SupplierPayment)).Sum(m => m.Amount)
                + bankDay.Where(e => e.Kind is not (BankEntryKind.Expense or BankEntryKind.SupplierPayment or BankEntryKind.CardSettlement or BankEntryKind.Reversal)).Sum(e => e.Amount);
            rows.Add(new DailyRowDto(
                d, shifts.Any(s => s.BusinessDay == d && s.Status == ShiftStatus.Open), sold.Sum(l => l.Quantity), total, total - cash, cash,
                shifts.Where(s => s.BusinessDay == d).Sum(s => s.CashVariance ?? 0), expenses.Where(e => e.ExpenseDate == d).Sum(e => e.Total),
                -safeDay.Where(m => m.Kind == CashMovementKind.SupplierPayment).Sum(m => m.Amount) - bankDay.Where(e => e.Kind == BankEntryKind.SupplierPayment).Sum(e => e.Amount),
                other, safeEnd - safeDay.Sum(m => m.Amount), safeEnd, bankEnd - bankDay.Sum(e => e.Amount), bankEnd, stock));
        }
        return new DailyReportDto(q.From, to, fuels.Select(f => new DailyFuelNameDto(f.Fuel.Id, f.Fuel.Code, f.Fuel.Name, f.Fuel.NameAr, f.Fuel.ColorHex)).ToList(), rows);
    }
}
