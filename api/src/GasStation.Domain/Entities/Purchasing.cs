using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

/// <summary>A company that sells fuel or services to the stations. Shared by every branch.</summary>
public class Supplier : AuditableEntity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? NameAr { get; set; }
    /// <summary>Saudi VAT registration number (15 digits, starts and ends with 3).</summary>
    public string? VatNumber { get; set; }
    public string? ContactName { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    /// <summary>Days from invoice date to due date when an invoice gives none.</summary>
    public int PaymentTermsDays { get; set; } = 30;
    public bool IsActive { get; set; } = true;
}

public enum PurchaseOrderStatus
{
    Open = 0,
    PartiallyReceived = 1,
    Received = 2,
    Cancelled = 3,
}

/// <summary>Fuel ordered from a supplier for one branch. Deliveries received against it fill its lines.</summary>
public class PurchaseOrder : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Guid SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    /// <summary>PO-BRANCHCODE-YEAR-0001, unique per branch.</summary>
    public required string Number { get; set; }
    public DateTime OrderedAt { get; set; }
    public DateOnly? ExpectedOn { get; set; }
    public PurchaseOrderStatus Status { get; set; }
    public decimal NetTotal { get; set; }
    public decimal VatTotal { get; set; }
    public decimal Total { get; set; }
    public string? Notes { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public List<PurchaseOrderLine> Lines { get; set; } = [];
}

public class PurchaseOrderLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PurchaseOrderId { get; set; }
    public Guid FuelProductId { get; set; }
    public FuelProduct? FuelProduct { get; set; }
    public decimal OrderedLitres { get; set; }
    /// <summary>Agreed price per litre before VAT.</summary>
    public decimal UnitCost { get; set; }
    public decimal ReceivedLitres { get; set; }
}

public enum SupplierInvoiceStatus
{
    Unpaid = 0,
    PartiallyPaid = 1,
    Paid = 2,
    Cancelled = 3,
}

/// <summary>A bill from a supplier that the station owes. Payments reduce what is due.</summary>
public class SupplierInvoice : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Guid SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public Guid? PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    /// <summary>The supplier's own invoice number; unique per supplier.</summary>
    public required string InvoiceNumber { get; set; }
    public DateOnly InvoiceDate { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal NetAmount { get; set; }
    public decimal VatAmount { get; set; }
    public decimal Total { get; set; }
    public decimal PaidAmount { get; set; }
    public SupplierInvoiceStatus Status { get; set; }
    public string? Notes { get; set; }
    public string? CancelReason { get; set; }
    public List<SupplierPayment> Payments { get; set; } = [];
}

/// <summary>Money paid to a supplier against one invoice. Cash payments leave the branch safe.</summary>
public class SupplierPayment : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Guid SupplierId { get; set; }
    public Guid SupplierInvoiceId { get; set; }
    public SupplierInvoice? SupplierInvoice { get; set; }
    public DateTime PaidAt { get; set; }
    public decimal Amount { get; set; }
    /// <summary>A PAYMENT_METHOD reference code, e.g. BANK_TRANSFER or CASH.</summary>
    public required string Method { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }
}

public enum ExpensePaidFrom
{
    /// <summary>Cash taken from the branch safe; recorded in the safe ledger.</summary>
    Safe = 0,
    /// <summary>Paid by bank transfer or company card; no cash moves at the branch.</summary>
    Bank = 1,
}

/// <summary>A running cost of a branch: electricity, repairs, salaries and the like.</summary>
public class Expense : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    /// <summary>An EXPENSE_CATEGORY reference code.</summary>
    public required string CategoryCode { get; set; }
    /// <summary>Business day the cost belongs to.</summary>
    public DateOnly ExpenseDate { get; set; }
    public required string Description { get; set; }
    public string? Vendor { get; set; }
    public decimal NetAmount { get; set; }
    public decimal VatAmount { get; set; }
    public decimal Total { get; set; }
    public ExpensePaidFrom PaidFrom { get; set; }
    /// <summary>Receipt or transfer number.</summary>
    public string? Reference { get; set; }
    public bool IsVoided { get; set; }
    public string? VoidReason { get; set; }
}
