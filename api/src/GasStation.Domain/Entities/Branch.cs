using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

/// <summary>How a branch records its fuel sales.</summary>
public enum SalesEntryMode
{
    /// <summary>Every sale is entered at the till and gets its own invoice.</summary>
    EverySale = 0,
    /// <summary>Litres not invoiced at the till become sales when the shift closes, from the pump meters.</summary>
    ShiftTotals = 1,
}

public class Branch : AuditableEntity
{
    public Guid CompanyId { get; set; }
    public Company? Company { get; set; }

    /// <summary>Short unique code, e.g. "RUH-01".</summary>
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? NameAr { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    /// <summary>National address building number (4 digits); ZATCA needs it on phase 2 invoices.</summary>
    public string? BuildingNumber { get; set; }
    /// <summary>National address district (city subdivision).</summary>
    public string? District { get; set; }
    /// <summary>National address postal code (5 digits).</summary>
    public string? PostalCode { get; set; }
    public string? Phone { get; set; }
    public SalesEntryMode SalesEntry { get; set; } = SalesEntryMode.EverySale;
    public bool IsActive { get; set; } = true;

    public ICollection<UserBranch> UserBranches { get; set; } = new List<UserBranch>();
}

/// <summary>Grants a non-admin user access to a branch.</summary>
public class UserBranch
{
    public Guid UserId { get; set; }
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
}
