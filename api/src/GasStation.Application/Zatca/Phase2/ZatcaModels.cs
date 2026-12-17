using GasStation.Domain.Entities;

namespace GasStation.Application.Zatca.Phase2;

/// <summary>A national address as UBL carries it.</summary>
public sealed record ZatcaAddress(string Street, string BuildingNumber, string District, string City, string PostalCode, string CountryCode = "SA");

public sealed record ZatcaParty(string Name, string VatNumber, ZatcaAddress Address, string? CommercialRegistration);

public sealed record ZatcaLine(int LineNo, string Name, decimal Quantity, string UnitCode, decimal NetAmount, decimal VatAmount, decimal VatRate);

/// <summary>Everything needed to write one UBL 2.1 document. Amounts are positive, also on credit notes.</summary>
public sealed record ZatcaInvoiceModel
{
    public required ZatcaDocumentType Type { get; init; }
    public required InvoiceKind Kind { get; init; }
    public required string Number { get; init; }
    public required Guid Uuid { get; init; }
    /// <summary>Issue time in the seller's local time (Asia/Riyadh), as ZATCA expects on the document and in the QR.</summary>
    public required DateTime IssuedLocal { get; init; }
    public required long Icv { get; init; }
    public required string PreviousHash { get; init; }
    public required ZatcaParty Seller { get; init; }
    /// <summary>Required on standard documents; simplified ones may leave it out.</summary>
    public ZatcaParty? Buyer { get; init; }
    public required IReadOnlyList<ZatcaLine> Lines { get; init; }
    public required decimal NetTotal { get; init; }
    public required decimal VatTotal { get; init; }
    public required decimal GrandTotal { get; init; }
    /// <summary>UNTDID 4461 payment means codes (10 cash, 48 card, 42 bank transfer, 30 credit, 1 other).</summary>
    public required IReadOnlyList<string> PaymentMeansCodes { get; init; }
    /// <summary>Credit and debit notes: the number of the invoice they correct.</summary>
    public string? BillingReference { get; init; }
    /// <summary>Credit and debit notes: why it was issued.</summary>
    public string? Reason { get; init; }
    /// <summary>Debit notes only appear in onboarding compliance checks (type code 383).</summary>
    public bool IsDebitNote { get; init; }
    public string Currency { get; init; } = "SAR";
}

/// <summary>A signed document ready to send.</summary>
public sealed record ZatcaSignedDocument(string Xml, string InvoiceHash, string? QrCode);

/// <summary>Subject of the CSR for one unit.</summary>
public sealed record ZatcaCsrSubject(
    string CommonName, string SerialNumber, string OrganizationName, string OrganizationUnit, string VatNumber,
    string InvoiceTypes, string Address, string BusinessCategory, string Environment);

public sealed record ZatcaKeyAndCsr(byte[] PrivateKeyPkcs8, string CsrPem);

/// <summary>Key, CSR, signing and the phase 2 QR. Implemented in Infrastructure (BouncyCastle, XML canonicalization).</summary>
public interface IZatcaCrypto
{
    ZatcaKeyAndCsr CreateKeyAndCsr(ZatcaCsrSubject subject);
    /// <summary>Writes the UBL, signs it with the unit's key and certificate (XAdES) and, for simplified documents, adds the QR.</summary>
    ZatcaSignedDocument Sign(ZatcaInvoiceModel model, byte[] privateKeyPkcs8, string binarySecurityToken, DateTime signingTimeUtc);
    /// <summary>Expiry of the certificate inside ZATCA's binarySecurityToken.</summary>
    DateTime CertificateNotAfter(string binarySecurityToken);
    /// <summary>The QR inside a cleared standard document returned by ZATCA, if any.</summary>
    string? ReadQr(string xml);
}

/// <summary>Encrypts small secrets at rest (unit private keys, CSID secrets).</summary>
public interface ISecretProtector
{
    bool IsConfigured { get; }
    string Protect(byte[] plaintext);
    byte[] Unprotect(string protectedValue);
}

public sealed record ZatcaCsidResponse(string RequestId, string BinarySecurityToken, string Secret, string? DispositionMessage);

public sealed record ZatcaMessage(string Type, string Code, string Message);

/// <summary>Outcome of one call to Fatoora. <see cref="HttpStatus"/> 0 means it could not be reached.</summary>
public sealed record ZatcaApiResult(
    int HttpStatus, string? Status, IReadOnlyList<ZatcaMessage> Messages, string? ClearedInvoiceBase64, string? RawError)
{
    public bool Reached => HttpStatus != 0;
    public bool HasErrors => Messages.Any(m => m.Type == "ERROR");
}

/// <summary>The Fatoora e-invoicing API (compliance, CSIDs, reporting, clearance).</summary>
public interface IZatcaGateway
{
    Task<ZatcaCsidResponse> RequestComplianceCsidAsync(string environment, string csrPem, string otp, CancellationToken ct);
    Task<ZatcaApiResult> ComplianceCheckAsync(string environment, string token, string secret, ZatcaSignedDocument doc, Guid uuid, CancellationToken ct);
    Task<ZatcaCsidResponse> RequestProductionCsidAsync(string environment, string complianceToken, string complianceSecret, string complianceRequestId, CancellationToken ct);
    Task<ZatcaCsidResponse> RenewProductionCsidAsync(string environment, string token, string secret, string csrPem, string otp, CancellationToken ct);
    Task<ZatcaApiResult> ReportAsync(string environment, string token, string secret, ZatcaSignedDocument doc, Guid uuid, CancellationToken ct);
    Task<ZatcaApiResult> ClearAsync(string environment, string token, string secret, ZatcaSignedDocument doc, Guid uuid, CancellationToken ct);
}

/// <summary>Fatoora said no (onboarding call). The message is ZATCA's own where it gave one.</summary>
public sealed class ZatcaApiException(string message, int httpStatus) : Exception(message)
{
    public int HttpStatus { get; } = httpStatus;
}
