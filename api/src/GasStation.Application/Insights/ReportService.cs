using GasStation.Application.Common;
using GasStation.Application.Sales;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Insights;

/// <summary>Period reports for a branch: sales, fuel margin and VAT. Sums run in memory (SQLite cannot sum decimals).</summary>
public sealed class ReportService(IAppDbContext db, IBranchAccessService access) : IReportService
{
    /// <summary>Deliveries this far before the period end set the average cost of a fuel.</summary>
    public const int CostLookbackDays = 90;

    public async Task<SalesReportDto> SalesAsync(ReportQuery q, CancellationToken ct = default)
    {
        await CheckAsync(access, q, ct);
        var invoices = await db.SaleInvoices.AsNoTracking().Include(i => i.Lines).ThenInclude(l => l.FuelProduct).Include(i => i.Payments)
            .Where(i => i.BranchId == q.BranchId && i.BusinessDay >= q.From && i.BusinessDay <= q.To).ToListAsync(ct);
        var live = invoices.Where(i => i.Status != InvoiceStatus.Voided).ToList();

        var meter = await MeterSalesQueries.LoadAsync(db, q.BranchId, q.From, q.To, ct);

        var days = new List<DailySalesDto>();
        for (var d = q.From; d <= q.To; d = d.AddDays(1))
        {
            var day = live.Where(i => i.BusinessDay == d).ToList();
            var m = meter.Lines.Where(x => x.BusinessDay == d).ToList();
            days.Add(new DailySalesDto(d, day.Count, day.Sum(i => i.Lines.Sum(l => l.Quantity)) + m.Sum(x => x.Quantity), day.Sum(i => i.NetTotal) + m.Sum(x => x.NetAmount),
                day.Sum(i => i.VatTotal) + m.Sum(x => x.VatAmount), day.Sum(i => i.GrandTotal) + m.Sum(x => x.Total)));
        }
        var byFuel = live.SelectMany(i => i.Lines).Select(l => (l.FuelProductId, l.FuelProduct, l.Quantity, l.NetAmount, l.LineTotal))
            .Concat(meter.Lines.Select(m => (m.FuelProductId, m.FuelProduct, m.Quantity, m.NetAmount, LineTotal: m.Total))).GroupBy(l => l.FuelProductId)
            .Select(g => { var f = g.First().FuelProduct!; return new FuelSalesDto(f.Id, f.Code, f.Name, f.NameAr, g.Sum(l => l.Quantity), g.Sum(l => l.NetAmount), g.Sum(l => l.LineTotal)); })
            .OrderByDescending(f => f.Total).ToList();
        var byPayment = live.SelectMany(i => i.Payments).Select(p => (p.Method, p.Amount))
            .Concat(meter.Payments.Select(p => (p.Method, p.Amount))).GroupBy(p => p.Method)
            .Select(g => new PaymentAmountDto(g.Key, g.Sum(p => p.Amount))).OrderByDescending(p => p.Amount).ToList();
        var totals = new SalesTotalsReport(live.Count, invoices.Count - live.Count, byFuel.Sum(f => f.Litres),
            days.Sum(d => d.Net), days.Sum(d => d.Vat), days.Sum(d => d.Total));
        return new SalesReportDto(q.From, q.To, totals, days, byFuel, byPayment);
    }

    public async Task<MarginReportDto> MarginAsync(ReportQuery q, CancellationToken ct = default)
    {
        var sales = await SalesAsync(q, ct);
        var cost = await UnitCostsAsync(db, q.BranchId, q.From, q.To, ct);

        var fuels = sales.ByFuel.Select(f =>
        {
            var unit = cost.GetValueOrDefault(f.FuelProductId);
            decimal? c = unit is { } u ? Vat.Money(f.Litres * u) : null;
            decimal? m = c is { } cc ? f.Net - cc : null;
            return new FuelMarginDto(f.FuelProductId, f.FuelCode, f.FuelName, f.FuelNameAr, f.Litres, f.Net, unit, c, m,
                m is { } mm && f.Litres > 0 ? decimal.Round(mm / f.Litres, 4) : null);
        }).ToList();
        var complete = fuels.All(f => f.Cost is not null);
        var expenses = (await db.Expenses.AsNoTracking().Where(e => e.BranchId == q.BranchId && !e.IsVoided && e.ExpenseDate >= q.From && e.ExpenseDate <= q.To)
            .Select(e => e.NetAmount).ToListAsync(ct)).Sum();
        decimal? fuelCost = complete ? fuels.Sum(f => f.Cost ?? 0) : null;
        decimal? gross = complete ? sales.Totals.Net - fuelCost : null;
        return new MarginReportDto(q.From, q.To, fuels, sales.Totals.Net, fuelCost, gross, expenses, gross - expenses, complete);
    }

    /// <summary>Average delivered cost per litre of each fuel; a fuel without priced deliveries is missing or null.</summary>
    internal static async Task<IReadOnlyDictionary<Guid, decimal?>> UnitCostsAsync(IAppDbContext db, Guid branchId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var end = BusinessDay.Window(to, settings.TimeZone, settings.BusinessDayCutoff).EndUtc;
        var start = end.AddDays(-CostLookbackDays - (to.DayNumber - from.DayNumber));
        var deliveries = await db.FuelDeliveries.AsNoTracking().Include(d => d.Tank)
            .Where(d => d.BranchId == branchId && d.UnitCost != null && d.DeliveredAt >= start && d.DeliveredAt < end)
            .Select(d => new { d.Tank!.FuelProductId, d.ReceivedLitres, UnitCost = d.UnitCost!.Value }).ToListAsync(ct);
        return deliveries.GroupBy(d => d.FuelProductId).ToDictionary(g => g.Key,
            g => g.Sum(d => d.ReceivedLitres) == 0 ? (decimal?)null : decimal.Round(g.Sum(d => d.ReceivedLitres * d.UnitCost) / g.Sum(d => d.ReceivedLitres), 4));
    }

    public async Task<VatReportDto> VatAsync(ReportQuery q, CancellationToken ct = default)
    {
        await CheckAsync(access, q, ct);
        var sales = await db.SaleInvoices.AsNoTracking()
            .Where(i => i.BranchId == q.BranchId && i.BusinessDay >= q.From && i.BusinessDay <= q.To && i.Status != InvoiceStatus.Voided)
            .Select(i => new { i.NetTotal, i.VatTotal, i.Kind }).ToListAsync(ct);
        var meter = (await MeterSalesQueries.LoadAsync(db, q.BranchId, q.From, q.To, ct)).Lines;
        var bills = await db.SupplierInvoices.AsNoTracking()
            .Where(i => i.BranchId == q.BranchId && i.InvoiceDate >= q.From && i.InvoiceDate <= q.To && i.Status != SupplierInvoiceStatus.Cancelled)
            .Select(i => new { i.NetAmount, i.VatAmount }).ToListAsync(ct);
        var expenses = await db.Expenses.AsNoTracking()
            .Where(e => e.BranchId == q.BranchId && !e.IsVoided && e.ExpenseDate >= q.From && e.ExpenseDate <= q.To)
            .Select(e => new { e.NetAmount, e.VatAmount }).ToListAsync(ct);
        var output = sales.Sum(s => s.VatTotal) + meter.Sum(m => m.VatAmount);
        var input = bills.Sum(b => b.VatAmount) + expenses.Sum(e => e.VatAmount);
        return new VatReportDto(q.From, q.To, sales.Sum(s => s.NetTotal) + meter.Sum(m => m.NetAmount), output, bills.Sum(b => b.NetAmount), bills.Sum(b => b.VatAmount),
            expenses.Sum(e => e.NetAmount), expenses.Sum(e => e.VatAmount), input, output - input,
            sales.Count(s => s.Kind == InvoiceKind.Simplified), sales.Count(s => s.Kind == InvoiceKind.Standard));
    }

    internal static async Task CheckAsync(IBranchAccessService access, ReportQuery q, CancellationToken ct)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        if (q.To < q.From) throw new BusinessRuleException("The end date is before the start date.");
        if (q.To.DayNumber - q.From.DayNumber > 366) throw new BusinessRuleException("Choose a range of one year or less.");
    }
}
