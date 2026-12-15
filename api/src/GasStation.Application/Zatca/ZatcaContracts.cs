namespace GasStation.Application.Zatca;

/// <summary>Settings section "Zatca". Phase 2 (Fatoora clearance and reporting) needs the taxpayer's own onboarding.</summary>
public sealed class ZatcaOptions
{
    public const string Section = "Zatca";
    /// <summary>
    /// Turns phase 2 on: branches with an active unit sign every sale as UBL XML and report or clear it with ZATCA.
    /// Off (the default), the app behaves exactly as in phase 1.
    /// </summary>
    public bool Phase2Enabled { get; set; }
    /// <summary>Sandbox (ZATCA developer portal), Simulation or Production. "None" with phase 2 off.</summary>
    public string Environment { get; set; } = "None";
    /// <summary>Longest range the monitor checks in one request.</summary>
    public int MaxRangeDays { get; set; } = 92;

    /// <summary>
    /// Base64 of 32 random bytes. Encrypts unit private keys and CSID secrets at rest. Required once phase 2 is on;
    /// keep it in User Secrets or an environment variable, never in appsettings or git. Losing it means onboarding again.
    /// </summary>
    public string? KeyEncryptionKey { get; set; }
    /// <summary>Overrides the Fatoora base URL picked from <see cref="Environment"/> (for a proxy). Usually empty.</summary>
    public string? BaseUrl { get; set; }
    /// <summary>Invoice kinds the unit is onboarded for: "1100" standard and simplified, "0100" simplified only.</summary>
    public string InvoiceTypes { get; set; } = "1100";
    /// <summary>Solution name in the EGS serial ("1-name|2-version|3-unit id").</summary>
    public string SolutionName { get; set; } = "GasStation";
    public string SolutionVersion { get; set; } = "1.0";
    /// <summary>Industry written into the CSR (businessCategory).</summary>
    public string BusinessCategory { get; set; } = "Fuel retail";
    /// <summary>Background sender: how often it looks for documents to send.</summary>
    public int SubmitIntervalSeconds { get; set; } = 30;
    /// <summary>Background sender on or off. Off still lets a manager send documents with "Retry" on the monitor.</summary>
    public bool SubmitEnabled { get; set; } = true;
    /// <summary>Documents sent per run, oldest counter first.</summary>
    public int SubmitBatchSize { get; set; } = 50;
    /// <summary>Seconds to wait for Fatoora before treating the attempt as failed and trying later.</summary>
    public int HttpTimeoutSeconds { get; set; } = 30;
}

public enum ZatcaCheckStatus { Pass = 0, Info = 1, Warning = 2, Fail = 3 }

/// <summary>One problem found. <see cref="Detail"/> is a value for the message (a missing number, a VAT number), not a sentence.</summary>
public sealed record ZatcaIssueDto(Guid? InvoiceId, string? InvoiceNumber, string? Detail);

/// <summary>
/// One compliance check. Codes: sellerVat, sellerArabicName, sellerAddress, sellerCr, sequence, chain, unchained,
/// totals, buyerVat, voidReason; with phase 2 on also onboarding, nationalAddress, notSigned, pending, rejected, warnings.
/// </summary>
public sealed record ZatcaCheckDto(string Code, ZatcaCheckStatus Status, int Count, IReadOnlyList<ZatcaIssueDto> Examples);

public sealed record ZatcaComplianceDto(
    DateOnly From, DateOnly To, int Invoices, int Simplified, int Standard, int Voided, int Chained,
    IReadOnlyList<ZatcaCheckDto> Seller, IReadOnlyList<ZatcaCheckDto> InvoiceChecks, bool Phase2Enabled, string Environment,
    ZatcaPhase2SummaryDto? Phase2);

/// <summary>Phase 2 status of the branch for the range: its unit and what happened to its documents.</summary>
public sealed record ZatcaPhase2SummaryDto(
    string DeviceStatus, DateTime? CertificateExpiresAt, int Documents, int Reported, int Cleared, int Warnings, int Pending, int Rejected);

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
