using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

/// <summary>A bank account a branch banks its takings into and pays from.</summary>
public class BankAccount : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public required string BankName { get; set; }
    /// <summary>A short name people recognise, e.g. "Rajhi current".</summary>
    public required string AccountName { get; set; }
    /// <summary>IBAN or account number, as printed on the statement.</summary>
    public string? AccountNumber { get; set; }
    public bool IsActive { get; set; } = true;
}

public enum BankEntryKind
{
    /// <summary>Balance on the day the account was added to the app (±).</summary>
    OpeningBalance = 0,
    /// <summary>Cash taken from the branch safe and paid in (+).</summary>
    Deposit = 1,
    /// <summary>A supplier paid by transfer, cheque or card (−).</summary>
    SupplierPayment = 2,
    /// <summary>A branch expense paid from the bank (−).</summary>
    Expense = 3,
    /// <summary>Money sent to another branch by an approved branch transfer (−).</summary>
    TransferOut = 4,
    /// <summary>Money received from another branch by an approved branch transfer (+).</summary>
    TransferIn = 5,
    /// <summary>Card and mada sales paid in by the acquiring bank (+).</summary>
    CardSettlement = 6,
    /// <summary>Cash drawn out into the branch safe (−).</summary>
    Withdrawal = 7,
    /// <summary>Bank fees and charges (−).</summary>
    BankCharge = 8,
    /// <summary>Any other money in, e.g. owner capital (+).</summary>
    OtherIn = 9,
    /// <summary>Any other money out, e.g. owner drawings (−).</summary>
    OtherOut = 10,
    /// <summary>Reversal of an earlier entry, e.g. a voided bank expense (±).</summary>
    Reversal = 11,
}

/// <summary>One line of a bank account's book. Amount is signed: positive into the account, negative out.</summary>
public class BankEntry : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Guid BankAccountId { get; set; }
    public BankAccount? BankAccount { get; set; }
    public BankEntryKind Kind { get; set; }
    public decimal Amount { get; set; }
    public DateTime OccurredAt { get; set; }
    /// <summary>Slip, transfer or statement reference.</summary>
    public string? Reference { get; set; }
    public string? Note { get; set; }
    public Guid? SupplierPaymentId { get; set; }
    public Guid? ExpenseId { get; set; }
    public Guid? BranchTransferId { get; set; }
    /// <summary>The shift whose card machine total this line is.</summary>
    public Guid? ShiftId { get; set; }
    /// <summary>The safe movement on the other side of a deposit or withdrawal.</summary>
    public Guid? CashMovementId { get; set; }
}

public enum BranchTransferKind
{
    /// <summary>Money physically moved from one branch's safe or bank to another's.</summary>
    Money = 0,
    /// <summary>One branch paid another branch's supplier bill. No money moves between them; the other branch now owes it.</summary>
    BillPayment = 1,
}

public enum BranchTransferStatus
{
    /// <summary>Entered by a manager; waits for the owner. Moves no money yet.</summary>
    Pending = 0,
    /// <summary>Booked: the safes or bank accounts moved and the balance between the branches changed.</summary>
    Approved = 1,
    Rejected = 2,
    /// <summary>Withdrawn by the person who entered it before approval.</summary>
    Cancelled = 3,
}

/// <summary>
/// Money that went from one branch to another, or a bill one branch paid for another. Every approved transfer makes the
/// receiving branch owe the sending branch; a transfer the other way pays it back.
/// </summary>
public class BranchTransfer : AuditableEntity
{
    /// <summary>TR-YEAR-00001, unique in the company.</summary>
    public required string Number { get; set; }
    public BranchTransferKind Kind { get; set; }
    public BranchTransferStatus Status { get; set; }
    public Guid FromBranchId { get; set; }
    public Branch? FromBranch { get; set; }
    public Guid ToBranchId { get; set; }
    public Branch? ToBranch { get; set; }
    public decimal Amount { get; set; }
    public DateTime OccurredAt { get; set; }
    /// <summary>Money left from this bank account; null means from the safe. Money transfers only.</summary>
    public Guid? FromBankAccountId { get; set; }
    /// <summary>Money arrived in this bank account; null means into the safe. Money transfers only.</summary>
    public Guid? ToBankAccountId { get; set; }
    /// <summary>The supplier payment behind a bill payment transfer.</summary>
    public Guid? SupplierPaymentId { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? RejectReason { get; set; }
}
