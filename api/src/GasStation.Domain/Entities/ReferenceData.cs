using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

/// <summary>A list of lookup values, e.g. "Expense categories".</summary>
public class ReferenceDataCategory : AuditableEntity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? NameAr { get; set; }
    public string? Description { get; set; }
    /// <summary>System categories are used by the app itself and cannot be deleted.</summary>
    public bool IsSystem { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<ReferenceDataValue> Values { get; set; } = new List<ReferenceDataValue>();
}

public class ReferenceDataValue : AuditableEntity
{
    public Guid CategoryId { get; set; }
    public ReferenceDataCategory? Category { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? NameAr { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
