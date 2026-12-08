using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

public class Company : AuditableEntity
{
    public required string Name { get; set; }
    public string? NameAr { get; set; }
    /// <summary>15-digit Saudi VAT registration number.</summary>
    public required string VatNumber { get; set; }
    public string? CommercialRegistration { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }

    public CompanySettings? Settings { get; set; }
    public ICollection<Branch> Branches { get; set; } = new List<Branch>();
}
