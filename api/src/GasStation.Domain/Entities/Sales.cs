using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

public enum InvoiceStatus
{
    Completed = 0,
    Voided = 1,
}

/// <summary>ZATCA invoice kinds: simplified (B2C, receipt) or standard (B2B, buyer VAT number).</summary>
public enum InvoiceKind
{
    Simplified = 0,
    Standard = 1,
}

/// <summary>A fuel sale. Totals are stored, never recomputed, so a later price or VAT change cannot alter history.</summary>
public class SaleInvoice : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }
    /// <summary>Per-branch sequential number, e.g. "MAIN-2026-000123".</summary>
    public required string Number { get; set; }
    public long Sequence { get; set; }
    /// <summary>Client-generated id that makes "record sale" safe to retry.</summary>
    public Guid ClientReference { get; set; }
    public DateTime IssuedAt { get; set; }
    public DateOnly BusinessDay { get; set; }
    public InvoiceKind Kind { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Completed;
    public Guid CashierId { get; set; }
    public Guid? ShiftId { get; set; }

    public string? CustomerName { get; set; }
    public string? CustomerVatNumber { get; set; }
    /// <summary>Buyer national address, required on standard (B2B) invoices once ZATCA phase 2 is on.</summary>
    public string? CustomerStreet { get; set; }
    public string? CustomerBuildingNumber { get; set; }
    public string? CustomerDistrict { get; set; }
    public string? CustomerCity { get; set; }
    public string? CustomerPostalCode { get; set; }

    public decimal VatRate { get; set; }
    public bool PricesIncludeVat { get; set; }
    public decimal NetTotal { get; set; }
    public decimal VatTotal { get; set; }
    public decimal GrandTotal { get; set; }

    public DateTime? VoidedAt { get; set; }
    public Guid? VoidedBy { get; set; }
    public string? VoidReason { get; set; }

    /// <summary>SHA-256 (Base64) of the invoice's fixed content and <see cref="PreviousHash"/>. Null for invoices issued before the chain started.</summary>
    public string? InvoiceHash { get; set; }
    /// <summary>The previous invoice's hash in this branch and year (ZATCA "PIH"); the first one uses the ZATCA genesis value.</summary>
    public string? PreviousHash { get; set; }

    public ICollection<SaleInvoiceLine> Lines { get; set; } = new List<SaleInvoiceLine>();
    public ICollection<SalePayment> Payments { get; set; } = new List<SalePayment>();
}

public class SaleInvoiceLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InvoiceId { get; set; }
    public int LineNo { get; set; }
    public Guid NozzleId { get; set; }
    public Nozzle? Nozzle { get; set; }
    public Guid TankId { get; set; }
    public Guid FuelProductId { get; set; }
    public FuelProduct? FuelProduct { get; set; }
    public required string Description { get; set; }
    /// <summary>Litres.</summary>
    public decimal Quantity { get; set; }
    /// <summary>Pump price per litre as set (VAT inclusive or not, per the invoice flag).</summary>
    public decimal UnitPrice { get; set; }
    public decimal NetAmount { get; set; }
    public decimal VatAmount { get; set; }
    public decimal LineTotal { get; set; }
}

public class SalePayment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InvoiceId { get; set; }
    /// <summary>Code from the PAYMENT_METHOD list, e.g. CASH, MADA.</summary>
    public required string Method { get; set; }
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
}

/// <summary>Next invoice number per branch and year. Updated inside the sale transaction.</summary>
public class InvoiceSequence
{
    public Guid BranchId { get; set; }
    public int Year { get; set; }
    public long LastNumber { get; set; }
    /// <summary>Hash of the last invoice issued under this sequence, so the next one can chain to it.</summary>
    public string? LastHash { get; set; }
    /// <summary>Optimistic concurrency token so two tills never take the same number.</summary>
    public Guid Version { get; set; } = Guid.NewGuid();
}
