namespace GasStation.Application.Zatca;

/// <summary>Settings section "Zatca". Phase 2 (Fatoora clearance and reporting) needs the taxpayer's own onboarding.</summary>
public sealed class ZatcaOptions
{
    public const string Section = "Zatca";
    /// <summary>True once the branch devices are onboarded with ZATCA and hold a production CSID.</summary>
    public bool Phase2Enabled { get; set; }
    /// <summary>Sandbox, Simulation or Production. Shown on the monitor only.</summary>
    public string Environment { get; set; } = "None";
    /// <summary>Longest range the monitor checks in one request.</summary>
    public int MaxRangeDays { get; set; } = 92;
}

public enum ZatcaCheckStatus { Pass = 0, Info = 1, Warning = 2, Fail = 3 }

/// <summary>One problem found. <see cref="Detail"/> is a value for the message (a missing number, a VAT number), not a sentence.</summary>
public sealed record ZatcaIssueDto(Guid? InvoiceId, string? InvoiceNumber, string? Detail);

/// <summary>
/// One compliance check. Codes: sellerVat, sellerArabicName, sellerAddress, sellerCr, sequence, chain, unchained,
/// totals, buyerVat, voidReason.
/// </summary>
public sealed record ZatcaCheckDto(string Code, ZatcaCheckStatus Status, int Count, IReadOnlyList<ZatcaIssueDto> Examples);

public sealed record ZatcaComplianceDto(
    DateOnly From, DateOnly To, int Invoices, int Simplified, int Standard, int Voided, int Chained,
    IReadOnlyList<ZatcaCheckDto> Seller, IReadOnlyList<ZatcaCheckDto> InvoiceChecks, bool Phase2Enabled, string Environment);

public sealed record ZatcaQuery
{
    public Guid BranchId { get; init; }
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }
}

public interface IZatcaMonitorService
{
    Task<ZatcaComplianceDto> CheckAsync(ZatcaQuery query, CancellationToken ct = default);
    /// <summary>The same checks without an access check, for the background alert scan.</summary>
    Task<ZatcaComplianceDto> CheckForSystemAsync(ZatcaQuery query, CancellationToken ct = default);
}
