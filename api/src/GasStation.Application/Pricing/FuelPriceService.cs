using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Pricing;

public sealed class FuelPriceService(IAppDbContext db, IBranchAccessService access, TimeProvider clock) : IFuelPriceService
{
    public async Task<IReadOnlyList<CurrentPriceDto>> GetBoardAsync(Guid branchId, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var now = Now();
        var products = await db.FuelProducts.AsNoTracking().Where(p => p.IsActive)
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Name).ToListAsync(ct);
        var prices = await db.FuelPrices.AsNoTracking().Where(p => p.BranchId == branchId).ToListAsync(ct);

        return products.Select(p =>
        {
            var mine = prices.Where(x => x.FuelProductId == p.Id).ToList();
            var current = mine.Where(x => x.EffectiveFrom <= now).MaxBy(x => x.EffectiveFrom);
            var next = mine.Where(x => x.EffectiveFrom > now).MinBy(x => x.EffectiveFrom);
            return new CurrentPriceDto(p.ToDto(), current is null ? null : Map(current, now), next is null ? null : Map(next, now));
        }).ToList();
    }

    public async Task<PagedResult<FuelPriceDto>> HistoryAsync(FuelPriceQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var now = Now();
        var query = db.FuelPrices.AsNoTracking().Where(p => p.BranchId == q.BranchId);
        if (q.FuelProductId is not null) query = query.Where(p => p.FuelProductId == q.FuelProductId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(p => p.EffectiveFrom)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        return new PagedResult<FuelPriceDto>(items.Select(p => Map(p, now)).ToList(), q.SafePage, q.SafePageSize, total);
    }

    public async Task<IReadOnlyList<FuelPriceDto>> SetAsync(SetFuelPriceRequest r, CancellationToken ct = default)
    {
        var now = Now();
        var effective = (r.EffectiveFrom?.ToUniversalTime() ?? now);
        if (effective < now.AddMinutes(-5))
            throw new BusinessRuleException("A new price cannot start in the past. Past sales keep the price that applied then.");
        if (!await db.FuelProducts.AnyAsync(p => p.Id == r.FuelProductId && p.IsActive, ct))
            throw new BusinessRuleException("Choose an active fuel.");

        var branchIds = r.BranchIds.Distinct().ToList();
        foreach (var id in branchIds) await access.EnsureAccessAsync(id, ct);
        if (await db.Branches.CountAsync(b => branchIds.Contains(b.Id) && b.IsActive, ct) != branchIds.Count)
            throw new BusinessRuleException("One or more branches do not exist or are inactive.");

        // Same moment twice would be ambiguous; the unique index also guards this.
        if (await db.FuelPrices.AnyAsync(p => branchIds.Contains(p.BranchId) && p.FuelProductId == r.FuelProductId && p.EffectiveFrom == effective, ct))
            throw new ConflictException("A price for this fuel already starts at that exact time.");

        var created = branchIds.Select(b => new FuelPrice
        {
            BranchId = b, FuelProductId = r.FuelProductId, PricePerLitre = r.PricePerLitre, EffectiveFrom = effective, Note = r.Note?.Trim(),
        }).ToList();
        db.FuelPrices.AddRange(created);
        await db.SaveChangesAsync(ct);
        return created.Select(p => Map(p, now)).ToList();
    }

    public async Task DeleteScheduledAsync(Guid id, CancellationToken ct = default)
    {
        var price = await db.FuelPrices.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Fuel price", id);
        await access.EnsureAccessAsync(price.BranchId, ct);
        if (price.EffectiveFrom <= Now()) throw new BusinessRuleException("This price is already in force and is kept for history.");
        db.FuelPrices.Remove(price);
        await db.SaveChangesAsync(ct);
    }

    public async Task<decimal?> GetPriceAtAsync(Guid branchId, Guid fuelProductId, DateTime atUtc, CancellationToken ct = default) =>
        await db.FuelPrices.AsNoTracking()
            .Where(p => p.BranchId == branchId && p.FuelProductId == fuelProductId && p.EffectiveFrom <= atUtc)
            .OrderByDescending(p => p.EffectiveFrom).Select(p => (decimal?)p.PricePerLitre).FirstOrDefaultAsync(ct);

    private DateTime Now() => clock.GetUtcNow().UtcDateTime;

    private static FuelPriceDto Map(FuelPrice p, DateTime now) =>
        new(p.Id, p.BranchId, p.FuelProductId, p.PricePerLitre, DateTime.SpecifyKind(p.EffectiveFrom, DateTimeKind.Utc), p.Note, p.EffectiveFrom > now, p.CreatedAt);
}
