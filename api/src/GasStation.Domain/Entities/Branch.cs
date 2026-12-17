using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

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
