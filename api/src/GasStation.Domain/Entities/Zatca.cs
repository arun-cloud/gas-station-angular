using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

/// <summary>Where a branch's e-invoicing unit stands in ZATCA onboarding.</summary>
public enum ZatcaDeviceStatus
{
    /// <summary>Key pair and CSR made; waiting for an OTP from the Fatoora portal.</summary>
    CsrCreated = 0,
    /// <summary>Compliance CSID issued; the compliance invoices still have to pass.</summary>
    ComplianceIssued = 1,
    /// <summary>All compliance invoices passed; the production CSID still has to be requested.</summary>
    CompliancePassed = 2,
    /// <summary>Production CSID issued: invoices are signed, reported and cleared.</summary>
    Active = 3,
    /// <summary>Replaced by a newer unit or turned off by an admin. Kept for its documents and chain.</summary>
    Retired = 4,
}

/// <summary>
/// One e-invoice generation solution unit (EGS) registered with ZATCA; the app keeps one active unit per branch.
/// Private key and CSID secrets are stored encrypted (AES-256-GCM with the Zatca:KeyEncryptionKey setting).
/// The unit owns the phase 2 counter (ICV) and previous-invoice hash (PIH), which run across years and never reset.
/// </summary>
public class ZatcaDevice : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }
    /// <summary>Sandbox, Simulation or Production; a unit only talks to the environment it was onboarded in.</summary>
    public required string Environment { get; set; }
    public ZatcaDeviceStatus Status { get; set; }
    /// <summary>CSR common name, e.g. "EGS1-RUH-01".</summary>
    public required string CommonName { get; set; }
    /// <summary>EGS serial in ZATCA's form "1-solution|2-model|3-serial".</summary>
    public required string SerialNumber { get; set; }
    /// <summary>Four flags: standard, simplified, (future), (future). "1100" issues both kinds.</summary>
    public required string InvoiceTypes { get; set; }

    /// <summary>secp256k1 private key (PKCS#8 DER), encrypted.</summary>
    public required string PrivateKeyEncrypted { get; set; }
    /// <summary>The CSR in PEM, as sent to ZATCA.</summary>
    public required string CsrPem { get; set; }

    /// <summary>Compliance certificate: ZATCA's binarySecurityToken (Base64 of the Base64 DER).</summary>
    public string? ComplianceToken { get; set; }
    public string? ComplianceSecretEncrypted { get; set; }
    public string? ComplianceRequestId { get; set; }

    public string? ProductionToken { get; set; }
    public string? ProductionSecretEncrypted { get; set; }
    public string? ProductionRequestId { get; set; }
    public DateTime? CertificateExpiresAt { get; set; }
    public DateTime? ActivatedAt { get; set; }

    /// <summary>Invoice counter value (ICV) of the last document this unit signed.</summary>
    public long LastIcv { get; set; }
    /// <summary>Hash of the last document this unit signed; the next one carries it as PIH.</summary>
    public string? LastInvoiceHash { get; set; }

    /// <summary>The last onboarding failure, in ZATCA's words where it gave any.</summary>
    public string? LastError { get; set; }

    /// <summary>Concurrency token: two tills never take the same counter value.</summary>
    public Guid Version { get; set; } = Guid.NewGuid();
}

public enum ZatcaDocumentType
{
    /// <summary>UBL type code 388.</summary>
    Invoice = 0,
    /// <summary>UBL type code 381, issued when a sale is voided.</summary>
    CreditNote = 1,
}

public enum ZatcaDocumentStatus
{
    /// <summary>Signed and waiting to be sent (or to be sent again after a temporary failure).</summary>
    Pending = 0,
    Reported = 1,
    Cleared = 2,
    /// <summary>ZATCA accepted it with warnings.</summary>
    AcceptedWithWarnings = 3,
    /// <summary>ZATCA refused it; sending it again will not help. Needs a correcting document.</summary>
    Rejected = 4,
}

/// <summary>A signed UBL 2.1 e-invoice or credit note for a sale, and its reporting or clearance result.</summary>
public class ZatcaDocument : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Guid DeviceId { get; set; }
    public ZatcaDevice? Device { get; set; }
    public Guid SaleInvoiceId { get; set; }
    public SaleInvoice? SaleInvoice { get; set; }

    public ZatcaDocumentType Type { get; set; }
    /// <summary>Simplified documents are reported; standard ones are cleared.</summary>
    public InvoiceKind Kind { get; set; }
    /// <summary>Document number shown on it (the sale number, or the sale number with "-CN" for a credit note).</summary>
    public required string Number { get; set; }
    public Guid Uuid { get; set; } = Guid.NewGuid();
    public long Icv { get; set; }
    /// <summary>Base64 SHA-256 of the canonical XML (ZATCA invoice hash).</summary>
    public required string InvoiceHash { get; set; }
    public required string PreviousHash { get; set; }
    /// <summary>The signed XML as sent. For a cleared standard document, the XML ZATCA returned replaces it.</summary>
    public required string Xml { get; set; }
    /// <summary>Phase 2 QR (Base64 TLV). For standard documents this comes from ZATCA once cleared.</summary>
    public string? QrCode { get; set; }

    public ZatcaDocumentStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public DateTime? LastAttemptAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    /// <summary>HTTP status of the last attempt (0 when ZATCA could not be reached).</summary>
    public int? LastHttpStatus { get; set; }
    /// <summary>ZATCA's warning and error messages from the last attempt, as JSON [{type, code, message}].</summary>
    public string? Messages { get; set; }
}
