using FluentValidation;
using GasStation.Domain.Entities;

namespace GasStation.Application.Equipment;

public sealed record FuelProductDto(Guid Id, string Code, string Name, string? NameAr, string ColorHex, int SortOrder, bool IsActive);
public sealed record SaveFuelProductRequest(string Code, string Name, string? NameAr, string ColorHex, int SortOrder);

public sealed record TankDto(
    Guid Id, Guid BranchId, int Number, FuelProductDto FuelProduct, decimal Capacity, decimal MinLevel,
    decimal CurrentLevel, decimal FillPercent, bool IsLow, bool IsActive, DateTime UpdatedAt);

public sealed record CreateTankRequest(Guid BranchId, int Number, Guid FuelProductId, decimal Capacity, decimal MinLevel, decimal OpeningLevel);
public sealed record UpdateTankRequest(int Number, decimal Capacity, decimal MinLevel);

public sealed record NozzleDto(
    Guid Id, Guid DispenserId, int Number, Guid TankId, int TankNumber, FuelProductDto FuelProduct,
    decimal TotalizerReading, bool IsActive);

public sealed record DispenserDto(
    Guid Id, Guid BranchId, int Number, string? Model, string? SerialNumber, DispenserStatus Status, bool IsActive,
    IReadOnlyList<NozzleDto> Nozzles);

public sealed record SaveDispenserRequest(Guid BranchId, int Number, string? Model, string? SerialNumber);
public sealed record SaveNozzleRequest(int Number, Guid TankId, decimal OpeningTotalizer);
public sealed record UpdateNozzleRequest(int Number, Guid TankId);
public sealed record SetDispenserStatusRequest(DispenserStatus Status);

public interface IFuelProductService
{
    Task<IReadOnlyList<FuelProductDto>> ListAsync(bool includeInactive, CancellationToken ct = default);
    Task<FuelProductDto> CreateAsync(SaveFuelProductRequest request, CancellationToken ct = default);
    Task<FuelProductDto> UpdateAsync(Guid id, SaveFuelProductRequest request, CancellationToken ct = default);
    Task<FuelProductDto> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default);
}

public interface ITankService
{
    Task<IReadOnlyList<TankDto>> ListAsync(Guid branchId, bool includeInactive, CancellationToken ct = default);
    Task<TankDto> CreateAsync(CreateTankRequest request, CancellationToken ct = default);
    Task<TankDto> UpdateAsync(Guid id, UpdateTankRequest request, CancellationToken ct = default);
    Task<TankDto> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default);
}

public interface IDispenserService
{
    Task<IReadOnlyList<DispenserDto>> ListAsync(Guid branchId, bool includeInactive, CancellationToken ct = default);
    Task<DispenserDto> CreateAsync(SaveDispenserRequest request, CancellationToken ct = default);
    Task<DispenserDto> UpdateAsync(Guid id, SaveDispenserRequest request, CancellationToken ct = default);
    Task<DispenserDto> SetStatusAsync(Guid id, DispenserStatus status, CancellationToken ct = default);
    Task<DispenserDto> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default);
    Task<DispenserDto> AddNozzleAsync(Guid dispenserId, SaveNozzleRequest request, CancellationToken ct = default);
    Task<DispenserDto> UpdateNozzleAsync(Guid nozzleId, UpdateNozzleRequest request, CancellationToken ct = default);
    Task<DispenserDto> SetNozzleActiveAsync(Guid nozzleId, bool isActive, CancellationToken ct = default);
}

public sealed class SaveFuelProductRequestValidator : AbstractValidator<SaveFuelProductRequest>
{
    public SaveFuelProductRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(30).Matches("^[A-Za-z0-9_]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.NameAr).MaximumLength(100);
        RuleFor(x => x.ColorHex).NotEmpty().Matches("^#[0-9A-Fa-f]{6}$").WithMessage("Colour must look like #1A2B3C.");
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 1000);
    }
}

public sealed class CreateTankRequestValidator : AbstractValidator<CreateTankRequest>
{
    public CreateTankRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.FuelProductId).NotEmpty();
        RuleFor(x => x.Number).InclusiveBetween(1, 99);
        RuleFor(x => x.Capacity).GreaterThan(0).LessThanOrEqualTo(1_000_000);
        RuleFor(x => x.MinLevel).GreaterThanOrEqualTo(0).LessThan(x => x.Capacity)
            .WithMessage("Alert level must be below the capacity.");
        RuleFor(x => x.OpeningLevel).GreaterThanOrEqualTo(0).LessThanOrEqualTo(x => x.Capacity)
            .WithMessage("Opening level cannot exceed the capacity.");
    }
}

public sealed class UpdateTankRequestValidator : AbstractValidator<UpdateTankRequest>
{
    public UpdateTankRequestValidator()
    {
        RuleFor(x => x.Number).InclusiveBetween(1, 99);
        RuleFor(x => x.Capacity).GreaterThan(0).LessThanOrEqualTo(1_000_000);
        RuleFor(x => x.MinLevel).GreaterThanOrEqualTo(0).LessThan(x => x.Capacity)
            .WithMessage("Alert level must be below the capacity.");
    }
}

public sealed class SaveDispenserRequestValidator : AbstractValidator<SaveDispenserRequest>
{
    public SaveDispenserRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.Number).InclusiveBetween(1, 99);
        RuleFor(x => x.Model).MaximumLength(100);
        RuleFor(x => x.SerialNumber).MaximumLength(100);
    }
}

public sealed class SaveNozzleRequestValidator : AbstractValidator<SaveNozzleRequest>
{
    public SaveNozzleRequestValidator()
    {
        RuleFor(x => x.Number).InclusiveBetween(1, 12);
        RuleFor(x => x.TankId).NotEmpty();
        RuleFor(x => x.OpeningTotalizer).GreaterThanOrEqualTo(0);
    }
}

public sealed class UpdateNozzleRequestValidator : AbstractValidator<UpdateNozzleRequest>
{
    public UpdateNozzleRequestValidator()
    {
        RuleFor(x => x.Number).InclusiveBetween(1, 12);
        RuleFor(x => x.TankId).NotEmpty();
    }
}

internal static class EquipmentMapping
{
    public static FuelProductDto ToDto(this FuelProduct p) =>
        new(p.Id, p.Code, p.Name, p.NameAr, p.ColorHex, p.SortOrder, p.IsActive);

    public static TankDto ToDto(this Tank t) => new(
        t.Id, t.BranchId, t.Number, t.FuelProduct!.ToDto(), t.Capacity, t.MinLevel, t.CurrentLevel,
        t.Capacity == 0 ? 0 : decimal.Round(t.CurrentLevel / t.Capacity * 100m, 1),
        t.CurrentLevel < t.MinLevel, t.IsActive, t.UpdatedAt);

    public static NozzleDto ToDto(this Nozzle n) => new(
        n.Id, n.DispenserId, n.Number, n.TankId, n.Tank!.Number, n.Tank.FuelProduct!.ToDto(), n.TotalizerReading, n.IsActive);

    public static DispenserDto ToDto(this Dispenser d) => new(
        d.Id, d.BranchId, d.Number, d.Model, d.SerialNumber, d.Status, d.IsActive,
        d.Nozzles.OrderBy(n => n.Number).Select(n => n.ToDto()).ToList());
}
