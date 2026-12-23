using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

public enum ShiftStatus
{
    Open = 0,
    Closed = 1,
}

/// <summary>
/// A branch shift: one cash drawer and one set of pump meter readings from opening to closing.
/// Only one shift per branch can be open at a time.
/// </summary>
public class Shift : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }
    public DateOnly BusinessDay { get; set; }
    /// <summary>1, 2, 3… within the business day.</summary>
    public int Number { get; set; }
    public ShiftStatus Status { get; set; } = ShiftStatus.Open;

    public DateTime OpenedAt { get; set; }
    public Guid OpenedBy { get; set; }
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedBy { get; set; }

    /// <summary>Cash put in the drawer at opening (taken from the safe).</summary>
    public decimal OpeningFloat { get; set; }
    /// <summary>Snapshot at close: float + cash sales − drops.</summary>
    public decimal? ExpectedCash { get; set; }
    public decimal? CountedCash { get; set; }
    /// <summary>Counted − expected. Positive is over, negative is short.</summary>
    public decimal? CashVariance { get; set; }

    /// <summary>Card machine total typed at close. Set only when the shift's sales came from the meters.</summary>
    public decimal? CardTotal { get; set; }
    /// <summary>The part of <see cref="CardTotal"/> that paid for meter sales (the rest paid till invoices).</summary>
    public decimal? MeterCardAmount { get; set; }

    public string? OpeningNotes { get; set; }
    public string? ClosingNotes { get; set; }

    public ICollection<ShiftNozzleReading> Readings { get; set; } = new List<ShiftNozzleReading>();
}

/// <summary>Electronic totalizer readings for one nozzle across one shift.</summary>
public class ShiftNozzleReading
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ShiftId { get; set; }
    public Guid NozzleId { get; set; }
    public Nozzle? Nozzle { get; set; }
    public decimal OpeningReading { get; set; }
    public decimal? ClosingReading { get; set; }
    /// <summary>Litres pumped for a test (calibration can, pump check) and poured back into the tank.</summary>
    public decimal TestLitres { get; set; }
    /// <summary>Closing − opening − test, stored at close.</summary>
    public decimal? MeterLitres { get; set; }
    /// <summary>Litres recorded as sales on this nozzle (till invoices plus meter sales), stored at close.</summary>
    public decimal? InvoicedLitres { get; set; }
}

/// <summary>
/// Fuel sold on one nozzle in a shift that was not invoiced at the till: meter litres less invoiced litres, booked when
/// the shift closes at a branch that enters shift totals. Not a tax invoice, so nothing is sent to ZATCA.
/// </summary>
public class MeterSale : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Guid ShiftId { get; set; }
    /// <summary>The shift's business day, so a night shift counts on the day it started.</summary>
    public DateOnly BusinessDay { get; set; }
    public DateTime SoldAt { get; set; }
    public Guid NozzleId { get; set; }
    public Guid TankId { get; set; }
    public Guid FuelProductId { get; set; }
    public FuelProduct? FuelProduct { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal NetAmount { get; set; }
    public decimal VatAmount { get; set; }
    public decimal Total { get; set; }
}

public enum CashMovementKind
{
    /// <summary>Float handed from the safe to the drawer when a shift opens (safe −).</summary>
    FloatIssued = 0,
    /// <summary>Cash taken from the drawer into the safe during a shift (safe +).</summary>
    Drop = 1,
    /// <summary>Counted drawer cash moved into the safe at shift close (safe +).</summary>
    ShiftHandover = 2,
    /// <summary>Cash taken from the safe to the bank (safe −).</summary>
    BankDeposit = 3,
    /// <summary>Manager correction, e.g. opening balance (safe ±).</summary>
    Adjustment = 4,
    /// <summary>Cash paid from the safe to a supplier (safe −).</summary>
    SupplierPayment = 5,
    /// <summary>Cash paid from the safe for a branch expense (safe −).</summary>
    Expense = 6,
    /// <summary>Cash sent to another branch by an approved branch transfer (safe −).</summary>
    TransferOut = 7,
    /// <summary>Cash received from another branch by an approved branch transfer (safe +).</summary>
    TransferIn = 8,
    /// <summary>Cash drawn from a bank account into the safe (safe +).</summary>
    BankWithdrawal = 9,
}

/// <summary>One line of the branch safe ledger. Amount is signed: positive into the safe, negative out.</summary>
public class CashMovement : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Guid? ShiftId { get; set; }
    public CashMovementKind Kind { get; set; }
    public decimal Amount { get; set; }
    public DateTime OccurredAt { get; set; }
    public string? BankName { get; set; }
    /// <summary>Deposit slip or drop bag number.</summary>
    public string? Reference { get; set; }
    public string? Note { get; set; }
    /// <summary>The branch transfer that moved this cash, for TransferIn and TransferOut.</summary>
    public Guid? BranchTransferId { get; set; }
}

public enum FaultSeverity
{
    Low = 0,
    Medium = 1,
    High = 2,
}

public enum FaultStatus
{
    Open = 0,
    InProgress = 1,
    Resolved = 2,
}

/// <summary>A reported equipment problem and its repair.</summary>
public class MaintenanceLog : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Guid? DispenserId { get; set; }
    public Dispenser? Dispenser { get; set; }
    public Guid? TankId { get; set; }
    public Tank? Tank { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public FaultSeverity Severity { get; set; } = FaultSeverity.Medium;
    public FaultStatus Status { get; set; } = FaultStatus.Open;
    /// <summary>When true the pump was set to Maintenance on report and back to Idle on resolve.</summary>
    public bool PumpOutOfService { get; set; }
    public DateTime ReportedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string? Resolution { get; set; }
    public string? Vendor { get; set; }
    public decimal? Cost { get; set; }
}
