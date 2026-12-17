using FluentValidation;
using GasStation.Application.Common;
using GasStation.Domain.Entities;

namespace GasStation.Application.Zatca.Phase2;

/// <summary>A branch and its e-invoicing unit, for the admin onboarding screen.</summary>
public sealed record ZatcaBranchUnitDto(
    Guid BranchId, string BranchCode, string BranchName, string? BranchNameAr,
    ZatcaDeviceDto? Device, IReadOnlyList<string> Missing);

/// <summary>
/// An e-invoicing unit. Never carries keys or secrets. <see cref="Missing"/> on the branch lists what blocks onboarding:
/// sellerVat, sellerCr, sellerArabicName, buildingNumber, district, postalCode, street, city.
/// </summary>
public sealed record ZatcaDeviceDto(
    Guid Id, string Environment, ZatcaDeviceStatus Status, string CommonName, string SerialNumber, string InvoiceTypes,
    DateTime CreatedAt, DateTime? ActivatedAt, DateTime? CertificateExpiresAt, long LastIcv, string? LastError);

public sealed record ZatcaSetupDto(bool Phase2Enabled, string Environment, bool EnvironmentValid, bool KeyConfigured, string InvoiceTypes,
    IReadOnlyList<ZatcaBranchUnitDto> Branches);

public sealed record StartOnboardingRequest(Guid BranchId);
public sealed record OtpRequest(string Otp);

public sealed class OtpRequestValidator : AbstractValidator<OtpRequest>
{
    public OtpRequestValidator() => RuleFor(x => x.Otp).NotEmpty().Matches("^[0-9]{6}$").WithMessage("The OTP is the 6-digit code from the Fatoora portal.");
}

public interface IZatcaOnboardingService
{
    Task<ZatcaSetupDto> GetSetupAsync(CancellationToken ct = default);
    /// <summary>Makes the unit's key pair and CSR. Replaces a unit that never reached Active.</summary>
    Task<ZatcaDeviceDto> StartAsync(StartOnboardingRequest request, CancellationToken ct = default);
    /// <summary>
    /// Runs the remaining onboarding steps: compliance CSID (needs the OTP), the compliance invoices, the production CSID.
    /// Each finished step is saved, so after a failure the call can be repeated and carries on where it stopped.
    /// </summary>
    Task<ZatcaDeviceDto> OnboardAsync(Guid deviceId, OtpRequest request, CancellationToken ct = default);
    /// <summary>New key and CSR for an active unit, exchanged for a new production CSID with a fresh OTP. The counter and chain carry on.</summary>
    Task<ZatcaDeviceDto> RenewAsync(Guid deviceId, OtpRequest request, CancellationToken ct = default);
    /// <summary>Stops using the unit. Its documents stay; pending ones are still sent with its credentials.</summary>
    Task<ZatcaDeviceDto> RetireAsync(Guid deviceId, CancellationToken ct = default);
}

public sealed record ZatcaDocumentDto(
    Guid Id, Guid SaleInvoiceId, string Number, ZatcaDocumentType Type, InvoiceKind Kind, long Icv, Guid Uuid,
    ZatcaDocumentStatus Status, int Attempts, DateTime CreatedAt, DateTime? LastAttemptAt, DateTime? NextAttemptAt,
    DateTime? CompletedAt, int? LastHttpStatus, IReadOnlyList<ZatcaMessage> Messages);

public sealed record ZatcaDocumentQuery : PageQuery
{
    public Guid BranchId { get; init; }
    public ZatcaDocumentStatus? Status { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
}

public sealed record ZatcaXmlDto(string FileName, string Xml);

public interface IZatcaDocumentService
{
    Task<PagedResult<ZatcaDocumentDto>> ListAsync(ZatcaDocumentQuery query, CancellationToken ct = default);
    Task<ZatcaXmlDto> GetXmlAsync(Guid id, CancellationToken ct = default);
    /// <summary>Sends a pending document now (a rejected one cannot be resent: it needs a correcting document).</summary>
    Task<ZatcaDocumentDto> RetryAsync(Guid id, CancellationToken ct = default);
    /// <summary>Background sender: sends due pending documents, oldest counter first. Returns how many were tried.</summary>
    Task<int> SubmitDueAsync(int batchSize, CancellationToken ct = default);
}

/// <summary>
/// Signs sales as ZATCA documents inside the sale's own save, so the counter and hash chain can never skip or fork.
/// Does nothing while phase 2 is off or the branch has no active unit.
/// </summary>
public interface IZatcaInvoiceIssuer
{
    /// <summary>True when phase 2 is on and the branch has an active unit in the configured environment.</summary>
    Task<bool> IsActiveAsync(Guid branchId, CancellationToken ct = default);
    /// <summary>Adds the signed document (tracked, not saved). Null when phase 2 does not apply.</summary>
    Task<ZatcaDocument?> IssueAsync(SaleInvoice sale, ZatcaDocumentType type, CancellationToken ct = default);
}

/// <summary>Wakes the background sender after a sale so documents go out within seconds, not at the next interval.</summary>
public interface IZatcaSubmissionSignal
{
    void Notify();
}
