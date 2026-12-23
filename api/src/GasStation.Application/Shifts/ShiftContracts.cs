using FluentValidation;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Sales;
using GasStation.Domain.Entities;

namespace GasStation.Application.Shifts;

public sealed record OpeningReadingRequest(Guid NozzleId, decimal OpeningReading);
public sealed record OpenShiftRequest(Guid BranchId, decimal OpeningFloat, string? Notes, IReadOnlyList<OpeningReadingRequest>? Readings);
public sealed record ClosingReadingRequest(Guid NozzleId, decimal? ClosingReading, decimal TestLitres);
public sealed record SaveReadingsRequest(IReadOnlyList<ClosingReadingRequest> Readings);
public sealed record CloseShiftRequest(decimal CountedCash, string? Notes, IReadOnlyList<ClosingReadingRequest> Readings, decimal? CardTotal = null);
public sealed record CashDropRequest(decimal Amount, string? Reference, string? Note);

public sealed record ShiftReadingDto(
    Guid NozzleId, int DispenserNumber, int NozzleNumber, FuelProductDto FuelProduct,
    decimal OpeningReading, decimal? ClosingReading, decimal TestLitres, decimal? MeterLitres, decimal InvoicedLitres,
    decimal? UnitPrice = null);

public sealed record ShiftCashDto(decimal OpeningFloat, decimal CashSales, decimal Drops, decimal Expected, decimal? Counted, decimal? Variance);
public sealed record ShiftDropDto(Guid Id, decimal Amount, DateTime OccurredAt, string? Reference, string? Note, string By);

public sealed record ShiftDto(
    Guid Id, Guid BranchId, DateOnly BusinessDay, int Number, ShiftStatus Status,
    DateTime OpenedAt, string OpenedBy, DateTime? ClosedAt, string? ClosedBy,
    string? OpeningNotes, string? ClosingNotes,
    IReadOnlyList<ShiftReadingDto> Readings, ShiftCashDto Cash, SalesTotalsDto Sales,
    IReadOnlyList<PaymentTotalDto> ByPayment, IReadOnlyList<ShiftDropDto> Drops, decimal VarianceTolerance,
    SalesEntryMode SalesEntry, decimal? CardTotal, decimal InvoicedNonCash, string? CardBankAccount);

public sealed record ShiftListItemDto(
    Guid Id, DateOnly BusinessDay, int Number, ShiftStatus Status, DateTime OpenedAt, DateTime? ClosedAt,
    string OpenedBy, decimal? CashVariance);

public sealed record ShiftQuery : PageQuery
{
    public Guid BranchId { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
}

public interface IShiftService
{
    Task<ShiftDto?> GetCurrentAsync(Guid branchId, CancellationToken ct = default);
    Task<ShiftDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<PagedResult<ShiftListItemDto>> ListAsync(ShiftQuery query, CancellationToken ct = default);
    Task<ShiftDto> OpenAsync(OpenShiftRequest request, CancellationToken ct = default);
    Task<ShiftDto> SaveReadingsAsync(Guid id, SaveReadingsRequest request, CancellationToken ct = default);
    Task<ShiftDto> DropAsync(Guid id, CashDropRequest request, CancellationToken ct = default);
    Task<ShiftDto> CloseAsync(Guid id, CloseShiftRequest request, CancellationToken ct = default);
    /// <summary>The open shift id for a branch, used to attach sales.</summary>
    Task<Guid?> OpenShiftIdAsync(Guid branchId, CancellationToken ct = default);
}

public sealed class OpenShiftRequestValidator : AbstractValidator<OpenShiftRequest>
{
    public OpenShiftRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.OpeningFloat).InclusiveBetween(0m, 1_000_000m);
        RuleFor(x => x.Notes).MaximumLength(500);
        RuleForEach(x => x.Readings).ChildRules(r => r.RuleFor(x => x.OpeningReading).GreaterThanOrEqualTo(0));
    }
}

public sealed class SaveReadingsRequestValidator : AbstractValidator<SaveReadingsRequest>
{
    public SaveReadingsRequestValidator() => RuleForEach(x => x.Readings).SetValidator(new ClosingReadingValidator());
}

public sealed class CloseShiftRequestValidator : AbstractValidator<CloseShiftRequest>
{
    public CloseShiftRequestValidator()
    {
        RuleFor(x => x.CountedCash).InclusiveBetween(0m, 10_000_000m);
        RuleFor(x => x.CardTotal).InclusiveBetween(0m, 10_000_000m).When(x => x.CardTotal is not null);
        RuleFor(x => x.Notes).MaximumLength(500);
        RuleForEach(x => x.Readings).SetValidator(new ClosingReadingValidator());
    }
}

public sealed class ClosingReadingValidator : AbstractValidator<ClosingReadingRequest>
{
    public ClosingReadingValidator()
    {
        RuleFor(x => x.NozzleId).NotEmpty();
        RuleFor(x => x.ClosingReading).GreaterThanOrEqualTo(0).When(x => x.ClosingReading is not null);
        RuleFor(x => x.TestLitres).InclusiveBetween(0m, 1000m);
    }
}

public sealed class CashDropRequestValidator : AbstractValidator<CashDropRequest>
{
    public CashDropRequestValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0).LessThanOrEqualTo(1_000_000m);
        RuleFor(x => x.Reference).MaximumLength(50);
        RuleFor(x => x.Note).MaximumLength(300);
    }
}
