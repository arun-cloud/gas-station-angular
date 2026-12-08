using FluentValidation;
using GasStation.Application.Common;
using GasStation.Domain.Entities;

namespace GasStation.Application.Maintenance;

public sealed record ReportFaultRequest(
    Guid BranchId, Guid? DispenserId, Guid? TankId, string Title, string? Description, FaultSeverity Severity, bool PumpOutOfService);

public sealed record UpdateFaultRequest(FaultStatus Status, FaultSeverity Severity, string? Resolution, string? Vendor, decimal? Cost);

public sealed record MaintenanceLogDto(
    Guid Id, Guid BranchId, Guid? DispenserId, int? DispenserNumber, Guid? TankId, int? TankNumber,
    string Title, string? Description, FaultSeverity Severity, FaultStatus Status, bool PumpOutOfService,
    DateTime ReportedAt, string ReportedBy, DateTime? ResolvedAt, string? Resolution, string? Vendor, decimal? Cost);

public sealed record MaintenanceQuery : PageQuery
{
    public Guid BranchId { get; init; }
    /// <summary>"open" = Open and InProgress; otherwise an exact status.</summary>
    public string? Status { get; init; }
}

public interface IMaintenanceService
{
    Task<PagedResult<MaintenanceLogDto>> ListAsync(MaintenanceQuery query, CancellationToken ct = default);
    Task<MaintenanceLogDto> ReportAsync(ReportFaultRequest request, CancellationToken ct = default);
    Task<MaintenanceLogDto> UpdateAsync(Guid id, UpdateFaultRequest request, CancellationToken ct = default);
}

public sealed class ReportFaultRequestValidator : AbstractValidator<ReportFaultRequest>
{
    public ReportFaultRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Description).MaximumLength(2000);
        RuleFor(x => x.Severity).IsInEnum();
        RuleFor(x => x.DispenserId).NotNull().When(x => x.PumpOutOfService).WithMessage("Choose the pump that is out of service.");
    }
}

public sealed class UpdateFaultRequestValidator : AbstractValidator<UpdateFaultRequest>
{
    public UpdateFaultRequestValidator()
    {
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Severity).IsInEnum();
        RuleFor(x => x.Resolution).NotEmpty().When(x => x.Status == FaultStatus.Resolved).WithMessage("Describe the repair.");
        RuleFor(x => x.Resolution).MaximumLength(2000);
        RuleFor(x => x.Vendor).MaximumLength(150);
        RuleFor(x => x.Cost).InclusiveBetween(0m, 10_000_000m).When(x => x.Cost is not null);
    }
}
