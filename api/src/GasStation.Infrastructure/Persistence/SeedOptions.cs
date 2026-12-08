namespace GasStation.Infrastructure.Persistence;

/// <summary>First-run data. Bound from "Seed" (env: Seed__AdminEmail, Seed__AdminPassword, ...).</summary>
public sealed class SeedOptions
{
    public const string Section = "Seed";

    public string? AdminEmail { get; set; }
    public string? AdminPassword { get; set; }
    public string AdminFullName { get; set; } = "System Administrator";
    public string CompanyName { get; set; } = "My Gas Station Company";
    /// <summary>Placeholder until the real VAT number is entered in Settings.</summary>
    public string CompanyVatNumber { get; set; } = "300000000000003";
    public bool CreateSampleBranch { get; set; } = true;
}
