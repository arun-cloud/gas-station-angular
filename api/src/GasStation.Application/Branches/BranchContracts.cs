using FluentValidation;
using GasStation.Application.Common;

namespace GasStation.Application.Branches;

public sealed record BranchDto(
    Guid Id, string Code, string Name, string? NameAr, string? Address, string? City, string? Phone,
    bool IsActive, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record SaveBranchRequest(
    string Code, string Name, string? NameAr, string? Address, string? City, string? Phone);

public sealed record BranchQuery : PageQuery
{
    public bool? IsActive { get; init; }
}

public interface IBranchService
{
    /// <summary>Branches the current user may access.</summary>
    Task<PagedResult<BranchDto>> ListAsync(BranchQuery query, CancellationToken ct = default);
    Task<BranchDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<BranchDto> CreateAsync(SaveBranchRequest request, CancellationToken ct = default);
    Task<BranchDto> UpdateAsync(Guid id, SaveBranchRequest request, CancellationToken ct = default);
    Task<BranchDto> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default);
}

public sealed class SaveBranchRequestValidator : AbstractValidator<SaveBranchRequest>
{
    public SaveBranchRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9-]+$")
            .WithMessage("Code may contain letters, digits and dashes only.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameAr).MaximumLength(150);
        RuleFor(x => x.Address).MaximumLength(300);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.Phone).MaximumLength(20);
    }
}
