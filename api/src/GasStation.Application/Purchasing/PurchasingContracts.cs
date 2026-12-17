using FluentValidation;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Domain.Entities;

namespace GasStation.Application.Purchasing;

// ---------- Suppliers ----------

public sealed record SupplierDto(
    Guid Id, string Code, string Name, string? NameAr, string? VatNumber, string? ContactName, string? Phone, string? Email,
    string? Address, int PaymentTermsDays, bool IsActive, decimal Outstanding, decimal Overdue);

public sealed record SaveSupplierRequest(
    string Code, string Name, string? NameAr, string? VatNumber, string? ContactName, string? Phone, string? Email,
    string? Address, int PaymentTermsDays, bool IsActive);

public sealed record SupplierQuery : PageQuery
{
    public bool? Active { get; init; }
}

public interface ISupplierService
{
    Task<PagedResult<SupplierDto>> ListAsync(SupplierQuery query, CancellationToken ct = default);
    Task<SupplierDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<SupplierDto> CreateAsync(SaveSupplierRequest request, CancellationToken ct = default);
    Task<SupplierDto> UpdateAsync(Guid id, SaveSupplierRequest request, CancellationToken ct = default);
}

// ---------- Purchase orders ----------

public sealed record PurchaseOrderLineRequest(Guid FuelProductId, decimal OrderedLitres, decimal UnitCost);

public sealed record CreatePurchaseOrderRequest(
    Guid BranchId, Guid SupplierId, DateOnly? ExpectedOn, string? Notes, IReadOnlyList<PurchaseOrderLineRequest> Lines);

public sealed record ReasonRequest(string Reason);

public sealed record PurchaseOrderLineDto(
    Guid Id, FuelProductDto FuelProduct, decimal OrderedLitres, decimal UnitCost, decimal ReceivedLitres, decimal RemainingLitres, decimal LineNet);

public sealed record PurchaseOrderDeliveryDto(Guid Id, DateTime DeliveredAt, string DeliveryNoteNumber, int TankNumber, decimal ReceivedLitres);

public sealed record PurchaseOrderInvoiceDto(Guid Id, string InvoiceNumber, decimal Total, SupplierInvoiceStatus Status);

public sealed record PurchaseOrderDto(
    Guid Id, Guid BranchId, string Number, Guid SupplierId, string SupplierName, DateTime OrderedAt, DateOnly? ExpectedOn,
    PurchaseOrderStatus Status, decimal NetTotal, decimal VatTotal, decimal Total, string? Notes, string? CancelReason,
    IReadOnlyList<PurchaseOrderLineDto> Lines, IReadOnlyList<PurchaseOrderDeliveryDto> Deliveries,
    IReadOnlyList<PurchaseOrderInvoiceDto> Invoices, string By);

public sealed record PurchaseOrderListItemDto(
    Guid Id, string Number, Guid SupplierId, string SupplierName, DateTime OrderedAt, DateOnly? ExpectedOn,
    PurchaseOrderStatus Status, decimal Total, decimal OrderedLitres, decimal ReceivedLitres, string FuelCodes);

public sealed record PurchaseOrderQuery : PageQuery
{
    public Guid BranchId { get; init; }
    public Guid? SupplierId { get; init; }
    public PurchaseOrderStatus? Status { get; init; }
    /// <summary>Only orders that can still receive fuel (Open or PartiallyReceived).</summary>
    public bool? Receivable { get; init; }
}

public interface IPurchaseOrderService
{
    Task<PagedResult<PurchaseOrderListItemDto>> ListAsync(PurchaseOrderQuery query, CancellationToken ct = default);
    Task<PurchaseOrderDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<PurchaseOrderDto> CreateAsync(CreatePurchaseOrderRequest request, CancellationToken ct = default);
    Task<PurchaseOrderDto> CancelAsync(Guid id, ReasonRequest request, CancellationToken ct = default);
    Task<PurchaseOrderDto> CompleteAsync(Guid id, CancellationToken ct = default);
}

/// <summary>Status rules shared by purchase orders and the deliveries that fill them.</summary>
public static class PurchaseOrderRules
{
    /// <summary>A line counts as received once 98% of its litres arrived (temperature and gauge allowance).</summary>
    public const decimal ReceivedShare = 0.98m;

    public static void Refresh(PurchaseOrder po)
    {
        if (po.Status is PurchaseOrderStatus.Cancelled or PurchaseOrderStatus.Received) return;
        if (po.Lines.All(l => l.ReceivedLitres >= l.OrderedLitres * ReceivedShare)) po.Status = PurchaseOrderStatus.Received;
        else if (po.Lines.Any(l => l.ReceivedLitres > 0)) po.Status = PurchaseOrderStatus.PartiallyReceived;
        else po.Status = PurchaseOrderStatus.Open;
    }

    public static bool CanReceive(PurchaseOrder po) => po.Status is PurchaseOrderStatus.Open or PurchaseOrderStatus.PartiallyReceived;
}

// ---------- Supplier invoices and payments ----------

public sealed record CreateSupplierInvoiceRequest(
    Guid BranchId, Guid SupplierId, Guid? PurchaseOrderId, string InvoiceNumber, DateOnly InvoiceDate, DateOnly? DueDate,
    decimal NetAmount, decimal VatAmount, string? Notes);

/// <summary>Pays one bill from the bill's own branch. BankAccountId is required for every method but cash.</summary>
public sealed record PaySupplierInvoiceRequest(
    decimal Amount, string Method, DateTime? PaidAt, string? Reference, string? Note, Guid? BankAccountId = null);

/// <summary>A payment as seen from one bill: Amount is the part that settled this bill, PaymentTotal the whole payment.</summary>
public sealed record SupplierPaymentDto(
    Guid Id, DateTime PaidAt, decimal Amount, string Method, string? Reference, string? Note, string By, decimal PaymentTotal,
    Guid PaidByBranchId);

public sealed record SupplierInvoiceDto(
    Guid Id, Guid BranchId, Guid SupplierId, string SupplierName, Guid? PurchaseOrderId, string? PurchaseOrderNumber,
    string InvoiceNumber, DateOnly InvoiceDate, DateOnly DueDate, decimal NetAmount, decimal VatAmount, decimal Total,
    decimal PaidAmount, decimal Balance, SupplierInvoiceStatus Status, bool IsOverdue, string? Notes, string? CancelReason,
    IReadOnlyList<SupplierPaymentDto> Payments);

public sealed record PayablesDto(decimal Outstanding, decimal Overdue, decimal DueNext7Days, PagedResult<SupplierInvoiceDto> Invoices);

public sealed record SupplierInvoiceQuery : PageQuery
{
    public Guid BranchId { get; init; }
    public Guid? SupplierId { get; init; }
    public SupplierInvoiceStatus? Status { get; init; }
    /// <summary>Only unpaid or part-paid invoices past their due date.</summary>
    public bool? Overdue { get; init; }
    /// <summary>Only invoices with something left to pay.</summary>
    public bool? Open { get; init; }
}

public interface ISupplierInvoiceService
{
    Task<PayablesDto> ListAsync(SupplierInvoiceQuery query, CancellationToken ct = default);
    Task<SupplierInvoiceDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<SupplierInvoiceDto> CreateAsync(CreateSupplierInvoiceRequest request, CancellationToken ct = default);
    Task<SupplierInvoiceDto> PayAsync(Guid id, PaySupplierInvoiceRequest request, CancellationToken ct = default);
    Task<SupplierInvoiceDto> CancelAsync(Guid id, ReasonRequest request, CancellationToken ct = default);
}

// ---------- Supplier payments over several bills ----------

public sealed record PaymentAllocationRequest(Guid InvoiceId, decimal Amount);

/// <summary>
/// One payment from BranchId to a supplier, split over that supplier's bills. Bills of other branches are allowed; each such
/// branch then owes the paying branch its share (an automatic branch transfer).
/// </summary>
public sealed record PaySupplierRequest(
    Guid SupplierId, Guid BranchId, string Method, Guid? BankAccountId, DateTime? PaidAt, string? Reference, string? Note,
    IReadOnlyList<PaymentAllocationRequest> Allocations);

public sealed record PaymentAllocationDto(Guid InvoiceId, string InvoiceNumber, Guid BranchId, string BranchCode, decimal Amount);

public sealed record SupplierPaymentDetailDto(
    Guid Id, Guid BranchId, string BranchCode, Guid SupplierId, string SupplierName, DateTime PaidAt, decimal Amount, string Method,
    string? BankAccount, string? Reference, string? Note, string By, IReadOnlyList<PaymentAllocationDto> Allocations,
    IReadOnlyList<string> TransferNumbers);

public sealed record OpenBillDto(
    Guid Id, Guid BranchId, string BranchCode, string BranchName, string? BranchNameAr, string InvoiceNumber, DateOnly InvoiceDate,
    DateOnly DueDate, decimal Total, decimal PaidAmount, decimal Balance, bool IsOverdue);

public sealed record SupplierBranchBalanceDto(
    Guid BranchId, string BranchCode, string BranchName, string? BranchNameAr, decimal Outstanding, decimal Overdue, int OpenBills);

/// <summary>What the company owes one supplier, split by branch, with the open bills and the latest payments.</summary>
public sealed record SupplierStatementDto(
    SupplierDto Supplier, IReadOnlyList<SupplierBranchBalanceDto> Branches, IReadOnlyList<OpenBillDto> OpenBills,
    IReadOnlyList<SupplierPaymentDetailDto> Payments);

public interface ISupplierPaymentService
{
    Task<SupplierPaymentDetailDto> PayAsync(PaySupplierRequest request, CancellationToken ct = default);
    Task<SupplierPaymentDetailDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<SupplierStatementDto> StatementAsync(Guid supplierId, CancellationToken ct = default);
}

// ---------- Expenses ----------

public sealed record CreateExpenseRequest(
    Guid BranchId, string CategoryCode, DateOnly? ExpenseDate, string Description, string? Vendor, decimal Total, decimal VatAmount,
    ExpensePaidFrom PaidFrom, string? Reference, Guid? BankAccountId = null);

public sealed record ExpenseDto(
    Guid Id, Guid BranchId, string CategoryCode, DateOnly ExpenseDate, string Description, string? Vendor, decimal NetAmount,
    decimal VatAmount, decimal Total, ExpensePaidFrom PaidFrom, string? Reference, bool IsVoided, string? VoidReason, string By, DateTime CreatedAt,
    Guid? BankAccountId);

public sealed record ExpenseCategoryTotalDto(string CategoryCode, decimal Total);

public sealed record ExpensesDto(DateOnly From, DateOnly To, decimal Total, decimal Vat, IReadOnlyList<ExpenseCategoryTotalDto> ByCategory, PagedResult<ExpenseDto> Items);

public sealed record ExpenseQuery : PageQuery
{
    public Guid BranchId { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public string? CategoryCode { get; init; }
}

public interface IExpenseService
{
    Task<ExpensesDto> ListAsync(ExpenseQuery query, CancellationToken ct = default);
    Task<ExpenseDto> CreateAsync(CreateExpenseRequest request, CancellationToken ct = default);
    Task<ExpenseDto> VoidAsync(Guid id, ReasonRequest request, CancellationToken ct = default);
}

// ---------- Validation ----------

public sealed class SaveSupplierRequestValidator : AbstractValidator<SaveSupplierRequest>
{
    public SaveSupplierRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9_-]+$")
            .WithMessage("Use letters, digits, dash or underscore.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NameAr).MaximumLength(150);
        RuleFor(x => x.VatNumber).Matches(@"^3\d{13}3$").When(x => !string.IsNullOrWhiteSpace(x.VatNumber))
            .WithMessage("VAT number must be 15 digits, starting and ending with 3.");
        RuleFor(x => x.ContactName).MaximumLength(100);
        RuleFor(x => x.Phone).MaximumLength(30);
        RuleFor(x => x.Email).EmailAddress().MaximumLength(150).When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Address).MaximumLength(300);
        RuleFor(x => x.PaymentTermsDays).InclusiveBetween(0, 365);
    }
}

public sealed class CreatePurchaseOrderRequestValidator : AbstractValidator<CreatePurchaseOrderRequest>
{
    public CreatePurchaseOrderRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.SupplierId).NotEmpty();
        RuleFor(x => x.Notes).MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Add at least one fuel line.")
            .Must(l => l.Select(x => x.FuelProductId).Distinct().Count() == l.Count).WithMessage("Each fuel can appear once per order.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.FuelProductId).NotEmpty();
            l.RuleFor(x => x.OrderedLitres).GreaterThan(0).LessThanOrEqualTo(1_000_000m);
            l.RuleFor(x => x.UnitCost).GreaterThan(0).LessThan(1000m);
        });
    }
}

public sealed class ReasonRequestValidator : AbstractValidator<ReasonRequest>
{
    public ReasonRequestValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(300);
}

public sealed class CreateSupplierInvoiceRequestValidator : AbstractValidator<CreateSupplierInvoiceRequest>
{
    public CreateSupplierInvoiceRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.SupplierId).NotEmpty();
        RuleFor(x => x.InvoiceNumber).NotEmpty().MaximumLength(50);
        RuleFor(x => x.NetAmount).GreaterThan(0).LessThan(100_000_000m);
        RuleFor(x => x.VatAmount).GreaterThanOrEqualTo(0).LessThanOrEqualTo(x => x.NetAmount)
            .WithMessage("VAT cannot be more than the net amount.");
        RuleFor(x => x.DueDate).GreaterThanOrEqualTo(x => x.InvoiceDate).When(x => x.DueDate is not null)
            .WithMessage("Due date cannot be before the invoice date.");
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

public sealed class PaySupplierInvoiceRequestValidator : AbstractValidator<PaySupplierInvoiceRequest>
{
    public PaySupplierInvoiceRequestValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0).LessThan(100_000_000m);
        RuleFor(x => x.Method).NotEmpty().MaximumLength(30);
        RuleFor(x => x.Reference).MaximumLength(50);
        RuleFor(x => x.Note).MaximumLength(300);
        RuleFor(x => x.BankAccountId).NotEmpty().When(x => !IsCash(x.Method)).WithMessage("Choose the bank account the money left.");
    }

    internal static bool IsCash(string? method) => string.Equals(method?.Trim(), "CASH", StringComparison.OrdinalIgnoreCase);
}

public sealed class PaySupplierRequestValidator : AbstractValidator<PaySupplierRequest>
{
    public PaySupplierRequestValidator()
    {
        RuleFor(x => x.SupplierId).NotEmpty();
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.Method).NotEmpty().MaximumLength(30);
        RuleFor(x => x.BankAccountId).NotEmpty().When(x => !PaySupplierInvoiceRequestValidator.IsCash(x.Method))
            .WithMessage("Choose the bank account the money left.");
        RuleFor(x => x.Reference).MaximumLength(50);
        RuleFor(x => x.Note).MaximumLength(300);
        RuleFor(x => x.Allocations).NotEmpty().WithMessage("Choose at least one bill to pay.")
            .Must(a => a.Select(x => x.InvoiceId).Distinct().Count() == a.Count).WithMessage("Each bill can appear once in a payment.")
            .Must(a => a.Count <= 100).WithMessage("A payment can settle at most 100 bills.");
        RuleForEach(x => x.Allocations).ChildRules(a =>
        {
            a.RuleFor(x => x.InvoiceId).NotEmpty();
            a.RuleFor(x => x.Amount).GreaterThan(0).LessThan(100_000_000m);
        });
    }
}

public sealed class CreateExpenseRequestValidator : AbstractValidator<CreateExpenseRequest>
{
    public CreateExpenseRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.CategoryCode).NotEmpty().MaximumLength(30);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Vendor).MaximumLength(150);
        RuleFor(x => x.Total).GreaterThan(0).LessThan(10_000_000m);
        RuleFor(x => x.VatAmount).GreaterThanOrEqualTo(0).LessThan(x => x.Total).WithMessage("VAT must be less than the total.");
        RuleFor(x => x.PaidFrom).IsInEnum();
        RuleFor(x => x.BankAccountId).NotEmpty().When(x => x.PaidFrom == ExpensePaidFrom.Bank).WithMessage("Choose the bank account that paid.");
        RuleFor(x => x.Reference).MaximumLength(50);
    }
}
