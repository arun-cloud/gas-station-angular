using FluentValidation;
using GasStation.Application.Common;
using GasStation.Application.Equipment;

namespace GasStation.Application.Stock;

public sealed record RecordDipRequest(Guid TankId, DateTime? MeasuredAt, decimal MeasuredLitres, decimal? DipHeightMm, decimal WaterLitres, bool AdjustBook, string? Note);

public sealed record ReceiveDeliveryRequest(
    Guid TankId, DateTime? DeliveredAt, string DeliveryNoteNumber, decimal NoteLitres, decimal ReceivedLitres,
    string? TruckPlate, string? DriverName, decimal? UnitCost, string? Note, Guid? SupplierId = null, Guid? PurchaseOrderId = null);

public sealed record TankDipDto(
    Guid Id, Guid TankId, int TankNumber, FuelProductDto FuelProduct, DateTime MeasuredAt, decimal MeasuredLitres,
    decimal? DipHeightMm, decimal WaterLitres, decimal BookLitres, decimal Variance, bool BookAdjusted, string? Note, string By);

public sealed record FuelDeliveryDto(
    Guid Id, Guid TankId, int TankNumber, FuelProductDto FuelProduct, DateTime DeliveredAt, string DeliveryNoteNumber,
    decimal NoteLitres, decimal ReceivedLitres, decimal ShortLitres, string? TruckPlate, string? DriverName,
    Guid? SupplierId, string? SupplierName, Guid? PurchaseOrderId, decimal? UnitCost, string? Note, string By);

public sealed record StockQuery : PageQuery
{
    public Guid BranchId { get; init; }
    public Guid? TankId { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
}

/// <summary>
/// How long a tank's fuel lasts at its recent pace. AverageDailyLitres is litres sold per day over the last
/// TankPace.WindowDays (or since the first sale, if later); the forecast is only trusted from 7 days of history.
/// </summary>
public sealed record TankOutlookDto(
    Guid TankId, int TankNumber, decimal CurrentLevel, decimal MinLevel, decimal AverageDailyLitres, int DaysOfHistory, bool EnoughHistory,
    decimal? DaysToReorder, decimal? DaysToEmpty, DateOnly? ReorderBy);

public interface IStockService
{
    /// <summary>Days until each active tank of the branch reaches its reorder level and runs dry.</summary>
    Task<IReadOnlyList<TankOutlookDto>> OutlookAsync(Guid branchId, CancellationToken ct = default);
    Task<PagedResult<TankDipDto>> ListDipsAsync(StockQuery query, CancellationToken ct = default);
    Task<TankDipDto> RecordDipAsync(RecordDipRequest request, CancellationToken ct = default);
    Task<PagedResult<FuelDeliveryDto>> ListDeliveriesAsync(StockQuery query, CancellationToken ct = default);
    Task<FuelDeliveryDto> ReceiveDeliveryAsync(ReceiveDeliveryRequest request, CancellationToken ct = default);
}

/// <summary>Resolves supplier names for deliveries (suppliers arrive in Phase 6).</summary>
public interface ISupplierNames
{
    Task<IReadOnlyDictionary<Guid, string>> GetAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
}

public sealed class RecordDipRequestValidator : AbstractValidator<RecordDipRequest>
{
    public RecordDipRequestValidator()
    {
        RuleFor(x => x.TankId).NotEmpty();
        RuleFor(x => x.MeasuredLitres).InclusiveBetween(0m, 1_000_000m);
        RuleFor(x => x.DipHeightMm).InclusiveBetween(0m, 10_000m).When(x => x.DipHeightMm is not null);
        RuleFor(x => x.WaterLitres).InclusiveBetween(0m, 100_000m);
        RuleFor(x => x.Note).MaximumLength(300);
    }
}

public sealed class ReceiveDeliveryRequestValidator : AbstractValidator<ReceiveDeliveryRequest>
{
    public ReceiveDeliveryRequestValidator()
    {
        RuleFor(x => x.TankId).NotEmpty();
        RuleFor(x => x.DeliveryNoteNumber).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NoteLitres).GreaterThan(0).LessThanOrEqualTo(100_000m);
        RuleFor(x => x.ReceivedLitres).GreaterThan(0).LessThanOrEqualTo(100_000m);
        RuleFor(x => x.TruckPlate).MaximumLength(20);
        RuleFor(x => x.DriverName).MaximumLength(100);
        RuleFor(x => x.UnitCost).GreaterThan(0).LessThan(1000m).When(x => x.UnitCost is not null);
        RuleFor(x => x.Note).MaximumLength(300);
    }
}
