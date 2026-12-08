using FluentValidation;

namespace GasStation.Application.ReferenceData;

public sealed record ReferenceValueDto(
    Guid Id, Guid CategoryId, string Code, string Name, string? NameAr, int SortOrder, bool IsActive);

public sealed record ReferenceCategoryDto(
    Guid Id, string Code, string Name, string? NameAr, string? Description, bool IsSystem, bool IsActive,
    IReadOnlyList<ReferenceValueDto> Values);

public sealed record SaveReferenceCategoryRequest(string Code, string Name, string? NameAr, string? Description);
public sealed record SaveReferenceValueRequest(string Code, string Name, string? NameAr, int SortOrder);

public interface IReferenceDataService
{
    Task<IReadOnlyList<ReferenceCategoryDto>> ListAsync(bool includeInactive, CancellationToken ct = default);
    /// <summary>Active values of a category, for dropdowns.</summary>
    Task<IReadOnlyList<ReferenceValueDto>> GetValuesAsync(string categoryCode, CancellationToken ct = default);
    Task<ReferenceCategoryDto> CreateCategoryAsync(SaveReferenceCategoryRequest request, CancellationToken ct = default);
    Task<ReferenceCategoryDto> UpdateCategoryAsync(Guid id, SaveReferenceCategoryRequest request, CancellationToken ct = default);
    Task<ReferenceCategoryDto> SetCategoryActiveAsync(Guid id, bool isActive, CancellationToken ct = default);
    Task<ReferenceValueDto> CreateValueAsync(Guid categoryId, SaveReferenceValueRequest request, CancellationToken ct = default);
    Task<ReferenceValueDto> UpdateValueAsync(Guid valueId, SaveReferenceValueRequest request, CancellationToken ct = default);
    Task<ReferenceValueDto> SetValueActiveAsync(Guid valueId, bool isActive, CancellationToken ct = default);
}

public sealed class SaveReferenceCategoryRequestValidator : AbstractValidator<SaveReferenceCategoryRequest>
{
    public SaveReferenceCategoryRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50).Matches("^[A-Za-z0-9_]+$")
            .WithMessage("Code may contain letters, digits and underscores only.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameAr).MaximumLength(150);
        RuleFor(x => x.Description).MaximumLength(500);
    }
}

public sealed class SaveReferenceValueRequestValidator : AbstractValidator<SaveReferenceValueRequest>
{
    public SaveReferenceValueRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50).Matches("^[A-Za-z0-9_]+$")
            .WithMessage("Code may contain letters, digits and underscores only.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameAr).MaximumLength(150);
        RuleFor(x => x.SortOrder).InclusiveBetween(0, 10000);
    }
}
