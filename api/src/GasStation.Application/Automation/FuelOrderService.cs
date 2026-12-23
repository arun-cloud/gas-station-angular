using GasStation.Application.Common;
using GasStation.Application.Stock;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Automation;

/// <summary>Tells staff what to order, so nobody has to call the owner. Tanks of the same fuel count together.</summary>
public sealed class FuelOrderService(IAppDbContext db, IBranchAccessService access, TimeProvider clock) : IFuelOrderService
{
    public async Task<FuelOrderPlanDto> PlanAsync(Guid branchId, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        return await BuildAsync(branchId, ct);
    }

    public async Task<FuelOrderPlanDto> BuildAsync(Guid branchId, CancellationToken ct = default)
    {
        var branch = await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == branchId, ct) ?? throw new NotFoundException("Branch", branchId);
        var set = await db.BranchAutomations.AsNoTracking().FirstOrDefaultAsync(a => a.BranchId == branchId, ct) ?? new BranchAutomation();
        var rules = new FuelOrderRules(set.ReorderDays, set.CoverDays, set.MaxLoadLitres, set.RoundToLitres);
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var today = BusinessDay.Of(now, settings.TimeZone, settings.BusinessDayCutoff);

        var tanks = await db.Tanks.AsNoTracking().Include(t => t.FuelProduct).Where(t => t.BranchId == branchId && t.IsActive).ToListAsync(ct);
        var pace = (await TankPace.LoadAsync(db, branchId, now, ct)).ToDictionary(p => p.TankId);
        var open = await db.PurchaseOrders.AsNoTracking()
            .Where(p => p.BranchId == branchId && (p.Status == PurchaseOrderStatus.Open || p.Status == PurchaseOrderStatus.PartiallyReceived))
            .SelectMany(p => p.Lines).Select(l => new { l.FuelProductId, l.OrderedLitres, l.ReceivedLitres }).ToListAsync(ct);

        var fuels = tanks.GroupBy(t => t.FuelProductId).Select(g =>
        {
            var fuel = g.First().FuelProduct!;
            var level = g.Sum(t => t.CurrentLevel);
            var capacity = g.Sum(t => t.Capacity);
            var min = g.Sum(t => t.MinLevel);
            var perDay = g.Sum(t => pace[t.Id].AverageDailyLitres);
            var onOrder = open.Where(l => l.FuelProductId == g.Key).Sum(l => Math.Max(0, l.OrderedLitres - l.ReceivedLitres));
            var advice = FuelOrderMath.Suggest(level, capacity, min, perDay, onOrder, rules);
            return (fuel.SortOrder, Dto: new FuelOrderDto(fuel.Id, fuel.Code, fuel.Name, fuel.NameAr, fuel.ColorHex, level, capacity, min, perDay,
                !g.All(t => pace[t.Id].EnoughHistory), perDay > 0 ? decimal.Round(Math.Max(0, level) / perDay, 1) : null, onOrder,
                advice.Action, advice.Litres, today.AddDays(advice.InDays), advice.CoversDays));
        }).OrderBy(f => f.Dto.Action == FuelOrderAction.OrderToday ? 0 : 1).ThenBy(f => f.SortOrder).ThenBy(f => f.Dto.FuelCode).Select(f => f.Dto).ToList();

        var totals = branch.SalesEntry == SalesEntryMode.ShiftTotals;
        var asOf = totals ? await db.Shifts.AsNoTracking().Where(s => s.BranchId == branchId && s.ClosedAt != null).MaxAsync(s => s.ClosedAt, ct) : null;
        return new FuelOrderPlanDto(today, totals, asOf, set.ReorderDays, set.CoverDays, fuels);
    }
}
