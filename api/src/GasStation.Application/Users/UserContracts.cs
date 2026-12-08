using FluentValidation;
using GasStation.Application.Auth;
using GasStation.Application.Common;
using GasStation.Domain.Enums;

namespace GasStation.Application.Users;

public sealed record UserListItemDto(
    Guid Id,
    string FullName,
    string Email,
    string? PhoneNumber,
    UserRole Role,
    UserStatus Status,
    IReadOnlyList<BranchSummaryDto> Branches,
    DateTime CreatedAt);

public sealed record UserQuery : PageQuery
{
    public UserStatus? Status { get; init; }
    public UserRole? Role { get; init; }
}

public sealed record CreateUserRequest(
    string FullName, string Email, string Password, string? PhoneNumber, UserRole Role, IReadOnlyList<Guid> BranchIds);

public sealed record UpdateUserRequest(string FullName, string? PhoneNumber, UserRole Role, IReadOnlyList<Guid> BranchIds);

public sealed record ApproveUserRequest(UserRole Role, IReadOnlyList<Guid> BranchIds);

public interface IUserAdminService
{
    Task<PagedResult<UserListItemDto>> ListAsync(UserQuery query, CancellationToken ct = default);
    Task<UserListItemDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<UserListItemDto> CreateAsync(CreateUserRequest request, CancellationToken ct = default);
    Task<UserListItemDto> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken ct = default);
    Task<UserListItemDto> ApproveAsync(Guid id, ApproveUserRequest request, CancellationToken ct = default);
    Task<UserListItemDto> SetStatusAsync(Guid id, UserStatus status, CancellationToken ct = default);
}

public sealed class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Password).ApplyPasswordRules();
        RuleFor(x => x.PhoneNumber).MaximumLength(20);
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.BranchIds).NotNull();
        RuleFor(x => x.BranchIds).NotEmpty().When(x => x.Role != UserRole.Admin)
            .WithMessage("Managers and cashiers need at least one branch.");
    }
}

public sealed class UpdateUserRequestValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.PhoneNumber).MaximumLength(20);
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.BranchIds).NotNull();
        RuleFor(x => x.BranchIds).NotEmpty().When(x => x.Role != UserRole.Admin)
            .WithMessage("Managers and cashiers need at least one branch.");
    }
}

public sealed class ApproveUserRequestValidator : AbstractValidator<ApproveUserRequest>
{
    public ApproveUserRequestValidator()
    {
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.BranchIds).NotNull();
        RuleFor(x => x.BranchIds).NotEmpty().When(x => x.Role != UserRole.Admin)
            .WithMessage("Managers and cashiers need at least one branch.");
    }
}

