using FluentValidation;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Domain.Entities;

namespace GasStation.Application.Calibration;

public sealed record CalibrationDto(
    Guid Id, Guid NozzleId, int DispenserNumber, int NozzleNumber, FuelProductDto FuelProduct,
    DateTime CalibratedAt, decimal MeterVolume, decimal MeasuredVolume, decimal VariancePercent, decimal TolerancePercent,
    CalibrationResult Result, string? PerformedBy, string? CertificateNumber, DateOnly? NextDueOn, string? Notes);

public enum CalibrationDueState { Never, Overdue, DueSoon, Ok }

public sealed record CalibrationDueDto(
    Guid NozzleId, int DispenserNumber, int NozzleNumber, FuelProductDto FuelProduct,
    DateTime? LastCalibratedAt, CalibrationResult? LastResult, DateOnly? NextDueOn, CalibrationDueState State);

public sealed record RecordCalibrationRequest(
    Guid NozzleId, DateTime CalibratedAt, decimal MeterVolume, decimal MeasuredVolume,
    string? PerformedBy, string? CertificateNumber, DateOnly? NextDueOn, string? Notes);

public sealed record CalibrationQuery : PageQuery
{
    public Guid BranchId { get; init; }
    public Guid? NozzleId { get; init; }
}

public interface ICalibrationService
{
    Task<PagedResult<CalibrationDto>> ListAsync(CalibrationQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<CalibrationDueDto>> DueAsync(Guid branchId, CancellationToken ct = default);
    Task<CalibrationDto> RecordAsync(RecordCalibrationRequest request, CancellationToken ct = default);
}

public sealed class RecordCalibrationRequestValidator : AbstractValidator<RecordCalibrationRequest>
{
    public RecordCalibrationRequestValidator()
    {
        RuleFor(x => x.NozzleId).NotEmpty();
        RuleFor(x => x.CalibratedAt).NotEmpty();
        RuleFor(x => x.MeterVolume).GreaterThan(0).LessThanOrEqualTo(1000);
        RuleFor(x => x.MeasuredVolume).GreaterThan(0).LessThanOrEqualTo(1000);
        RuleFor(x => x.PerformedBy).MaximumLength(150);
        RuleFor(x => x.CertificateNumber).MaximumLength(60);
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}
