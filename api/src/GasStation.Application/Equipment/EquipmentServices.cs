using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Equipment;

public sealed class FuelProductService(IAppDbContext db) : IFuelProductService
{
    public async Task<IReadOnlyList<FuelProductDto>> ListAsync(bool includeInactive, CancellationToken ct = default)
    {
        var q = db.FuelProducts.AsNoTracking();
        if (!includeInactive) q = q.Where(p => p.IsActive);
        var list = await q.OrderBy(p => p.SortOrder).ThenBy(p => p.Name).ToListAsync(ct);
        return list.Select(p => p.ToDto()).ToList();
    }

    public async Task<FuelProductDto> CreateAsync(SaveFuelProductRequest r, CancellationToken ct = default)
    {
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.FuelProducts.AnyAsync(p => p.Code == code, ct)) throw new ConflictException($"Fuel '{code}' already exists.");
        var p = new FuelProduct { Code = code, Name = r.Name.Trim(), NameAr = r.NameAr?.Trim(), ColorHex = r.ColorHex.ToUpperInvariant(), SortOrder = r.SortOrder };
        db.FuelProducts.Add(p);
        await db.SaveChangesAsync(ct);
        return p.ToDto();
    }

    public async Task<FuelProductDto> UpdateAsync(Guid id, SaveFuelProductRequest r, CancellationToken ct = default)
    {
        var p = await db.FuelProducts.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Fuel", id);
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.FuelProducts.AnyAsync(x => x.Code == code && x.Id != id, ct)) throw new ConflictException($"Fuel '{code}' already exists.");
        p.Code = code;
        p.Name = r.Name.Trim();
        p.NameAr = r.NameAr?.Trim();
        p.ColorHex = r.ColorHex.ToUpperInvariant();
        p.SortOrder = r.SortOrder;
        await db.SaveChangesAsync(ct);
        return p.ToDto();
    }

    public async Task<FuelProductDto> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        var p = await db.FuelProducts.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Fuel", id);
        if (!isActive && await db.Tanks.AnyAsync(t => t.FuelProductId == id && t.IsActive, ct))
            throw new BusinessRuleException("This fuel is stored in an active tank. Deactivate the tank first.");
        p.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        return p.ToDto();
    }
}

public sealed class TankService(IAppDbContext db, IBranchAccessService access) : ITankService
{
    public async Task<IReadOnlyList<TankDto>> ListAsync(Guid branchId, bool includeInactive, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var q = db.Tanks.AsNoTracking().Include(t => t.FuelProduct).Where(t => t.BranchId == branchId);
        if (!includeInactive) q = q.Where(t => t.IsActive);
        var list = await q.OrderBy(t => t.Number).ToListAsync(ct);
        return list.Select(t => t.ToDto()).ToList();
    }

    public async Task<TankDto> CreateAsync(CreateTankRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        if (!await db.Branches.AnyAsync(b => b.Id == r.BranchId && b.IsActive, ct))
            throw new BusinessRuleException("The branch does not exist or is inactive.");
        if (!await db.FuelProducts.AnyAsync(p => p.Id == r.FuelProductId && p.IsActive, ct))
            throw new BusinessRuleException("Choose an active fuel.");
        await EnsureNumberFreeAsync(r.BranchId, r.Number, null, ct);

        var tank = new Tank
        {
            BranchId = r.BranchId, Number = r.Number, FuelProductId = r.FuelProductId,
            Capacity = r.Capacity, MinLevel = r.MinLevel, CurrentLevel = r.OpeningLevel,
        };
        db.Tanks.Add(tank);
        await db.SaveChangesAsync(ct);
        return (await LoadAsync(tank.Id, ct)).ToDto();
    }

    public async Task<TankDto> UpdateAsync(Guid id, UpdateTankRequest r, CancellationToken ct = default)
    {
        var tank = await LoadAsync(id, ct);
        await access.EnsureAccessAsync(tank.BranchId, ct);
        if (r.Capacity < tank.CurrentLevel)
            throw new BusinessRuleException($"Capacity cannot be below the current stock of {tank.CurrentLevel:0.###} L.");
        await EnsureNumberFreeAsync(tank.BranchId, r.Number, id, ct);
        tank.Number = r.Number;
        tank.Capacity = r.Capacity;
        tank.MinLevel = r.MinLevel;
        await db.SaveChangesAsync(ct);
        return tank.ToDto();
    }

    public async Task<TankDto> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        var tank = await LoadAsync(id, ct);
        await access.EnsureAccessAsync(tank.BranchId, ct);
        if (!isActive && await db.Nozzles.AnyAsync(n => n.TankId == id && n.IsActive, ct))
            throw new BusinessRuleException("Nozzles still draw from this tank. Move or deactivate them first.");
        tank.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        return tank.ToDto();
    }

    private async Task EnsureNumberFreeAsync(Guid branchId, int number, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Tanks.AnyAsync(t => t.BranchId == branchId && t.Number == number && t.Id != exceptId, ct))
            throw new ConflictException($"Tank {number} already exists at this branch.");
    }

    private async Task<Tank> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Tanks.Include(t => t.FuelProduct).FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("Tank", id);
}

public sealed class DispenserService(IAppDbContext db, IBranchAccessService access) : IDispenserService
{
    public async Task<IReadOnlyList<DispenserDto>> ListAsync(Guid branchId, bool includeInactive, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var q = Query().AsNoTracking().Where(d => d.BranchId == branchId);
        if (!includeInactive) q = q.Where(d => d.IsActive);
        var list = await q.OrderBy(d => d.Number).ToListAsync(ct);
        if (!includeInactive)
            foreach (var d in list) d.Nozzles = d.Nozzles.Where(n => n.IsActive).ToList();
        return list.Select(d => d.ToDto()).ToList();
    }

    public async Task<DispenserDto> CreateAsync(SaveDispenserRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        if (!await db.Branches.AnyAsync(b => b.Id == r.BranchId && b.IsActive, ct))
            throw new BusinessRuleException("The branch does not exist or is inactive.");
        await EnsureNumberFreeAsync(r.BranchId, r.Number, null, ct);
        var d = new Dispenser { BranchId = r.BranchId, Number = r.Number, Model = r.Model?.Trim(), SerialNumber = r.SerialNumber?.Trim() };
        db.Dispensers.Add(d);
        await db.SaveChangesAsync(ct);
        return (await LoadAsync(d.Id, ct)).ToDto();
    }

    public async Task<DispenserDto> UpdateAsync(Guid id, SaveDispenserRequest r, CancellationToken ct = default)
    {
        var d = await LoadAsync(id, ct);
        await access.EnsureAccessAsync(d.BranchId, ct);
        if (r.BranchId != d.BranchId) throw new BusinessRuleException("A dispenser cannot move to another branch.");
        await EnsureNumberFreeAsync(d.BranchId, r.Number, id, ct);
        d.Number = r.Number;
        d.Model = r.Model?.Trim();
        d.SerialNumber = r.SerialNumber?.Trim();
        await db.SaveChangesAsync(ct);
        return d.ToDto();
    }

    public async Task<DispenserDto> SetStatusAsync(Guid id, DispenserStatus status, CancellationToken ct = default)
    {
        var d = await LoadAsync(id, ct);
        await access.EnsureAccessAsync(d.BranchId, ct);
        d.Status = status;
        await db.SaveChangesAsync(ct);
        return d.ToDto();
    }

    public async Task<DispenserDto> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        var d = await LoadAsync(id, ct);
        await access.EnsureAccessAsync(d.BranchId, ct);
        d.IsActive = isActive;
        if (!isActive) d.Status = DispenserStatus.Offline;
        await db.SaveChangesAsync(ct);
        return d.ToDto();
    }

    public async Task<DispenserDto> AddNozzleAsync(Guid dispenserId, SaveNozzleRequest r, CancellationToken ct = default)
    {
        var d = await LoadAsync(dispenserId, ct);
        await access.EnsureAccessAsync(d.BranchId, ct);
        if (d.Nozzles.Any(n => n.Number == r.Number))
            throw new ConflictException($"Nozzle {r.Number} already exists on this dispenser.");
        await EnsureTankUsableAsync(r.TankId, d.BranchId, ct);
        db.Nozzles.Add(new Nozzle { DispenserId = d.Id, Number = r.Number, TankId = r.TankId, TotalizerReading = r.OpeningTotalizer });
        await db.SaveChangesAsync(ct);
        return (await LoadAsync(dispenserId, ct)).ToDto();
    }

    public async Task<DispenserDto> UpdateNozzleAsync(Guid nozzleId, UpdateNozzleRequest r, CancellationToken ct = default)
    {
        var n = await db.Nozzles.Include(x => x.Dispenser).FirstOrDefaultAsync(x => x.Id == nozzleId, ct)
            ?? throw new NotFoundException("Nozzle", nozzleId);
        await access.EnsureAccessAsync(n.Dispenser!.BranchId, ct);
        if (await db.Nozzles.AnyAsync(x => x.DispenserId == n.DispenserId && x.Number == r.Number && x.Id != nozzleId, ct))
            throw new ConflictException($"Nozzle {r.Number} already exists on this dispenser.");
        await EnsureTankUsableAsync(r.TankId, n.Dispenser.BranchId, ct);
        n.Number = r.Number;
        n.TankId = r.TankId;
        await db.SaveChangesAsync(ct);
        return (await LoadAsync(n.DispenserId, ct)).ToDto();
    }

    public async Task<DispenserDto> SetNozzleActiveAsync(Guid nozzleId, bool isActive, CancellationToken ct = default)
    {
        var n = await db.Nozzles.Include(x => x.Dispenser).FirstOrDefaultAsync(x => x.Id == nozzleId, ct)
            ?? throw new NotFoundException("Nozzle", nozzleId);
        await access.EnsureAccessAsync(n.Dispenser!.BranchId, ct);
        n.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        return (await LoadAsync(n.DispenserId, ct)).ToDto();
    }

    private async Task EnsureTankUsableAsync(Guid tankId, Guid branchId, CancellationToken ct)
    {
        if (!await db.Tanks.AnyAsync(t => t.Id == tankId && t.BranchId == branchId && t.IsActive, ct))
            throw new BusinessRuleException("Choose an active tank at the same branch.");
    }

    private async Task EnsureNumberFreeAsync(Guid branchId, int number, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Dispensers.AnyAsync(d => d.BranchId == branchId && d.Number == number && d.Id != exceptId, ct))
            throw new ConflictException($"Dispenser {number} already exists at this branch.");
    }

    private IQueryable<Dispenser> Query() =>
        db.Dispensers.Include(d => d.Nozzles).ThenInclude(n => n.Tank).ThenInclude(t => t!.FuelProduct);

    private async Task<Dispenser> LoadAsync(Guid id, CancellationToken ct) =>
        await Query().FirstOrDefaultAsync(d => d.Id == id, ct) ?? throw new NotFoundException("Dispenser", id);
}
