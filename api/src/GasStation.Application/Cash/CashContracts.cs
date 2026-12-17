using FluentValidation;
using GasStation.Application.Common;
using GasStation.Domain.Entities;

namespace GasStation.Application.Cash;

/// <summary>Cash taken from the safe and paid into one of the branch's bank accounts.</summary>
public sealed record BankDepositRequest(Guid BranchId, Guid BankAccountId, decimal Amount, string Reference, DateTime? DepositedAt, string? Note);
public sealed record SafeAdjustmentRequest(Guid BranchId, decimal Amount, string Note);

public sealed record CashMovementDto(
    Guid Id, CashMovementKind Kind, decimal Amount, DateTime OccurredAt, Guid? ShiftId, string? BankName,
    string? Reference, string? Note, string By);

public sealed record SafeDto(decimal Balance, decimal DepositedThisMonth, PagedResult<CashMovementDto> Movements);

public sealed record SafeQuery : PageQuery
{
    public Guid BranchId { get; init; }
    public CashMovementKind? Kind { get; init; }
}

public interface ICashService
{
    Task<SafeDto> GetSafeAsync(SafeQuery query, CancellationToken ct = default);
    Task<CashMovementDto> DepositAsync(BankDepositRequest request, CancellationToken ct = default);
    Task<CashMovementDto> AdjustAsync(SafeAdjustmentRequest request, CancellationToken ct = default);
}

public sealed class BankDepositRequestValidator : AbstractValidator<BankDepositRequest>
{
    public BankDepositRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0).LessThanOrEqualTo(10_000_000m);
        RuleFor(x => x.BankAccountId).NotEmpty().WithMessage("Choose the bank account the cash was paid into.");
        RuleFor(x => x.Reference).NotEmpty().MaximumLength(50).WithMessage("Enter the deposit slip number.");
        RuleFor(x => x.Note).MaximumLength(300);
    }
}

public sealed class SafeAdjustmentRequestValidator : AbstractValidator<SafeAdjustmentRequest>
{
    public SafeAdjustmentRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.Amount).NotEqual(0).InclusiveBetween(-10_000_000m, 10_000_000m);
        RuleFor(x => x.Note).NotEmpty().MaximumLength(300).WithMessage("Say why the safe is being adjusted.");
    }
}
