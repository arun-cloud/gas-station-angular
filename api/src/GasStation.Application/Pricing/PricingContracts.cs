using FluentValidation;
using GasStation.Application.Common;
using GasStation.Application.Equipment;

namespace GasStation.Application.Pricing;

public sealed record FuelPriceDto(
    Guid Id, Guid BranchId, Guid FuelProductId, decimal PricePerLitre, DateTime EffectiveFrom, string? Note,
    bool IsScheduled, DateTime CreatedAt);

/// <summary>Price board row: what a fuel costs now at a branch, and any price already scheduled.</summary>
public sealed record CurrentPriceDto(FuelProductDto FuelProduct, FuelPriceDto? Current, FuelPriceDto? Next);

/// <summary>Sets a price for one fuel at one or more branches. EffectiveFrom null means now.</summary>
public sealed record SetFuelPriceRequest(
    IReadOnlyList<Guid> BranchIds, Guid FuelProductId, decimal PricePerLitre, DateTime? EffectiveFrom, string? Note);

public sealed record FuelPriceQuery : PageQuery
{
    public Guid BranchId { get; init; }
    public Guid? FuelProductId { get; init; }
}

public interface IFuelPriceService
{
    Task<IReadOnlyList<CurrentPriceDto>> GetBoardAsync(Guid branchId, CancellationToken ct = default);
    Task<PagedResult<FuelPriceDto>> HistoryAsync(FuelPriceQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<FuelPriceDto>> SetAsync(SetFuelPriceRequest request, CancellationToken ct = default);
    /// <summary>Only prices that have not taken effect yet can be removed.</summary>
    Task DeleteScheduledAsync(Guid id, CancellationToken ct = default);
    /// <summary>The price in force at a moment. Used when recording sales.</summary>
    Task<decimal?> GetPriceAtAsync(Guid branchId, Guid fuelProductId, DateTime atUtc, CancellationToken ct = default);
}

public sealed class SetFuelPriceRequestValidator : AbstractValidator<SetFuelPriceRequest>
{
    public SetFuelPriceRequestValidator()
    {
        RuleFor(x => x.BranchIds).NotEmpty().WithMessage("Choose at least one branch.");
        RuleFor(x => x.FuelProductId).NotEmpty();
        RuleFor(x => x.PricePerLitre).GreaterThan(0).LessThan(1000)
            .Must(p => decimal.Round(p, 3) == p).WithMessage("Use at most 3 decimal places.");
        RuleFor(x => x.Note).MaximumLength(300);
    }
}
