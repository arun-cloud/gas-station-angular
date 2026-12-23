using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Insights;

/// <summary>One call per screen: the branch's day at a glance, and every branch side by side.</summary>
public sealed class DashboardService(
    IAppDbContext db, IBranchAccessService access, ICurrentUser user, INotificationService notifications, IReportService reports, TimeProvider clock)
    : IDashboardService
{
    public async Task<BranchDashboardDto> BranchAsync(Guid branchId, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var today = BusinessDay.Of(clock.GetUtcNow().UtcDateTime, settings.TimeZone, settings.BusinessDayCutoff);
        var sales = await reports.SalesAsync(new ReportQuery { BranchId = branchId, From = today.AddDays(-13), To = today }, ct);
        var todaySales = sales.Days.Single(d => d.Day == today);
        var voidedToday = await db.SaleInvoices.CountAsync(i => i.BranchId == branchId && i.BusinessDay == today && i.Status == InvoiceStatus.Voided, ct);

        var tanks = await db.Tanks.AsNoTracking().Include(t => t.FuelProduct).Where(t => t.BranchId == branchId && t.IsActive)
            .OrderBy(t => t.Number).ToListAsync(ct);
        var shift = await db.Shifts.AsNoTracking().Where(s => s.BranchId == branchId && s.Status == ShiftStatus.Open)
            .Select(s => new OpenShiftDto(s.Id, s.Number, s.OpenedAt)).FirstOrDefaultAsync(ct);
        var lastClosed = await db.DayCloses.AsNoTracking().Where(d => d.BranchId == branchId)
            .OrderByDescending(d => d.BusinessDay).Select(d => (DateOnly?)d.BusinessDay).FirstOrDefaultAsync(ct);

        decimal? safe = null, owed = null, overdue = null, monthExpenses = null;
        if (user.Role is Domain.Enums.UserRole.Admin or Domain.Enums.UserRole.Manager)
        {
            safe = (await db.CashMovements.AsNoTracking().Where(m => m.BranchId == branchId).Select(m => m.Amount).ToListAsync(ct)).Sum();
            var open = await db.SupplierInvoices.AsNoTracking()
                .Where(i => i.BranchId == branchId && (i.Status == SupplierInvoiceStatus.Unpaid || i.Status == SupplierInvoiceStatus.PartiallyPaid))
                .Select(i => new { i.Total, i.PaidAmount, i.DueDate }).ToListAsync(ct);
            owed = open.Sum(i => i.Total - i.PaidAmount);
            overdue = open.Where(i => i.DueDate < today).Sum(i => i.Total - i.PaidAmount);
            var monthStart = new DateOnly(today.Year, today.Month, 1);
            monthExpenses = (await db.Expenses.AsNoTracking().Where(e => e.BranchId == branchId && !e.IsVoided && e.ExpenseDate >= monthStart && e.ExpenseDate <= today)
                .Select(e => e.Total).ToListAsync(ct)).Sum();
        }

        return new BranchDashboardDto(
            today,
            new SalesTotalsReport(todaySales.Invoices, voidedToday, todaySales.Litres, todaySales.Net, todaySales.Vat, todaySales.Total),
            sales.Days.Select(d => new DaySalesPointDto(d.Day, d.Total, d.Litres)).ToList(),
            tanks.Select(t => new TankLevelDto(t.Id, t.Number, t.FuelProduct!.Code, t.FuelProduct.Name, t.FuelProduct.NameAr, t.FuelProduct.ColorHex,
                t.CurrentLevel, t.Capacity, t.MinLevel)).ToList(),
            shift, await notifications.UnreadCountAsync(branchId, ct), safe, owed, overdue, lastClosed, monthExpenses);
    }

    public async Task<IReadOnlyList<BranchOverviewDto>> OverviewAsync(CancellationToken ct = default)
    {
        var ids = await access.GetAccessibleBranchIdsAsync(ct);
        var branches = await db.Branches.AsNoTracking().Where(b => b.IsActive && (ids == null || ids.Contains(b.Id))).OrderBy(b => b.Code).ToListAsync(ct);
        var branchIds = branches.Select(b => b.Id).ToList();
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var today = BusinessDay.Of(clock.GetUtcNow().UtcDateTime, settings.TimeZone, settings.BusinessDayCutoff);

        var sales = await db.SaleInvoices.AsNoTracking().Include(i => i.Lines)
            .Where(i => branchIds.Contains(i.BranchId) && i.BusinessDay == today && i.Status != InvoiceStatus.Voided).ToListAsync(ct);
        var meter = await db.MeterSales.AsNoTracking().Where(m => branchIds.Contains(m.BranchId) && m.BusinessDay == today)
            .Select(m => new { m.BranchId, m.Total, m.Quantity }).ToListAsync(ct);
        var open = await db.Shifts.AsNoTracking().Where(s => branchIds.Contains(s.BranchId) && s.Status == ShiftStatus.Open).Select(s => s.BranchId).ToListAsync(ct);
        var low = await db.Tanks.AsNoTracking().Where(t => branchIds.Contains(t.BranchId) && t.IsActive && t.CurrentLevel <= t.MinLevel).Select(t => t.BranchId).ToListAsync(ct);
        var alerts = await db.Notifications.AsNoTracking().Where(n => branchIds.Contains(n.BranchId) && n.ResolvedAt == null).Select(n => n.BranchId).ToListAsync(ct);
        var owed = await db.SupplierInvoices.AsNoTracking()
            .Where(i => branchIds.Contains(i.BranchId) && (i.Status == SupplierInvoiceStatus.Unpaid || i.Status == SupplierInvoiceStatus.PartiallyPaid))
            .Select(i => new { i.BranchId, Left = i.Total - i.PaidAmount }).ToListAsync(ct);
        var closes = await db.DayCloses.AsNoTracking().Where(d => branchIds.Contains(d.BranchId)).Select(d => new { d.BranchId, d.BusinessDay }).ToListAsync(ct);

        return branches.Select(b => new BranchOverviewDto(
            b.Id, b.Code, b.Name, b.NameAr,
            sales.Where(s => s.BranchId == b.Id).Sum(s => s.GrandTotal) + meter.Where(m => m.BranchId == b.Id).Sum(m => m.Total),
            sales.Where(s => s.BranchId == b.Id).Sum(s => s.Lines.Sum(l => l.Quantity)) + meter.Where(m => m.BranchId == b.Id).Sum(m => m.Quantity),
            open.Contains(b.Id), low.Count(x => x == b.Id), alerts.Count(x => x == b.Id),
            owed.Where(o => o.BranchId == b.Id).Sum(o => o.Left),
            closes.Where(c => c.BranchId == b.Id).Select(c => (DateOnly?)c.BusinessDay).Max())).ToList();
    }
}
