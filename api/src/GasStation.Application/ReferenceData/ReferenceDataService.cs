using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.ReferenceData;

public sealed class ReferenceDataService(IAppDbContext db) : IReferenceDataService
{
    public async Task<IReadOnlyList<ReferenceCategoryDto>> ListAsync(bool includeInactive, CancellationToken ct = default)
    {
        var query = db.ReferenceDataCategories.AsNoTracking().Include(c => c.Values).AsQueryable();
        if (!includeInactive) query = query.Where(c => c.IsActive);
        var list = await query.OrderBy(c => c.Name).ToListAsync(ct);
        return list.Select(c => Map(c, includeInactive)).ToList();
    }

    public async Task<IReadOnlyList<ReferenceValueDto>> GetValuesAsync(string categoryCode, CancellationToken ct = default)
    {
        var code = categoryCode.Trim().ToUpperInvariant();
        return await db.ReferenceDataValues.AsNoTracking()
            .Where(v => v.Category!.Code == code && v.Category.IsActive && v.IsActive)
            .OrderBy(v => v.SortOrder).ThenBy(v => v.Name)
            .Select(v => new ReferenceValueDto(v.Id, v.CategoryId, v.Code, v.Name, v.NameAr, v.SortOrder, v.IsActive))
            .ToListAsync(ct);
    }

    public async Task<ReferenceCategoryDto> CreateCategoryAsync(SaveReferenceCategoryRequest r, CancellationToken ct = default)
    {
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.ReferenceDataCategories.AnyAsync(c => c.Code == code, ct))
            throw new ConflictException($"A category with code '{code}' already exists.");
        var category = new ReferenceDataCategory { Code = code, Name = r.Name.Trim(), NameAr = r.NameAr?.Trim(), Description = r.Description?.Trim() };
        db.ReferenceDataCategories.Add(category);
        await db.SaveChangesAsync(ct);
        return Map(category, true);
    }

    public async Task<ReferenceCategoryDto> UpdateCategoryAsync(Guid id, SaveReferenceCategoryRequest r, CancellationToken ct = default)
    {
        var category = await LoadCategoryAsync(id, ct);
        var code = r.Code.Trim().ToUpperInvariant();
        if (category.IsSystem && code != category.Code)
            throw new BusinessRuleException("The code of a system category cannot be changed.");
        if (await db.ReferenceDataCategories.AnyAsync(c => c.Code == code && c.Id != id, ct))
            throw new ConflictException($"A category with code '{code}' already exists.");
        category.Code = code;
        category.Name = r.Name.Trim();
        category.NameAr = r.NameAr?.Trim();
        category.Description = r.Description?.Trim();
        await db.SaveChangesAsync(ct);
        return Map(category, true);
    }

    public async Task<ReferenceCategoryDto> SetCategoryActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        var category = await LoadCategoryAsync(id, ct);
        if (category.IsSystem && !isActive)
            throw new BusinessRuleException("System categories cannot be deactivated.");
        category.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        return Map(category, true);
    }

    public async Task<ReferenceValueDto> CreateValueAsync(Guid categoryId, SaveReferenceValueRequest r, CancellationToken ct = default)
    {
        var category = await LoadCategoryAsync(categoryId, ct);
        var code = r.Code.Trim().ToUpperInvariant();
        if (category.Values.Any(v => v.Code == code))
            throw new ConflictException($"Value '{code}' already exists in this category.");
        var value = new ReferenceDataValue
        {
            CategoryId = category.Id, Code = code, Name = r.Name.Trim(), NameAr = r.NameAr?.Trim(), SortOrder = r.SortOrder,
        };
        db.ReferenceDataValues.Add(value);
        await db.SaveChangesAsync(ct);
        return Map(value);
    }

    public async Task<ReferenceValueDto> UpdateValueAsync(Guid valueId, SaveReferenceValueRequest r, CancellationToken ct = default)
    {
        var value = await LoadValueAsync(valueId, ct);
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.ReferenceDataValues.AnyAsync(v => v.CategoryId == value.CategoryId && v.Code == code && v.Id != valueId, ct))
            throw new ConflictException($"Value '{code}' already exists in this category.");
        value.Code = code;
        value.Name = r.Name.Trim();
        value.NameAr = r.NameAr?.Trim();
        value.SortOrder = r.SortOrder;
        await db.SaveChangesAsync(ct);
        return Map(value);
    }

    public async Task<ReferenceValueDto> SetValueActiveAsync(Guid valueId, bool isActive, CancellationToken ct = default)
    {
        var value = await LoadValueAsync(valueId, ct);
        value.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        return Map(value);
    }

    private async Task<ReferenceDataCategory> LoadCategoryAsync(Guid id, CancellationToken ct) =>
        await db.ReferenceDataCategories.Include(c => c.Values).FirstOrDefaultAsync(c => c.Id == id, ct)
        ?? throw new NotFoundException("Reference category", id);

    private async Task<ReferenceDataValue> LoadValueAsync(Guid id, CancellationToken ct) =>
        await db.ReferenceDataValues.FirstOrDefaultAsync(v => v.Id == id, ct)
        ?? throw new NotFoundException("Reference value", id);

    private static ReferenceCategoryDto Map(ReferenceDataCategory c, bool includeInactive) => new(
        c.Id, c.Code, c.Name, c.NameAr, c.Description, c.IsSystem, c.IsActive,
        c.Values.Where(v => includeInactive || v.IsActive).OrderBy(v => v.SortOrder).ThenBy(v => v.Name).Select(Map).ToList());

    private static ReferenceValueDto Map(ReferenceDataValue v) =>
        new(v.Id, v.CategoryId, v.Code, v.Name, v.NameAr, v.SortOrder, v.IsActive);
}
