using FluentValidation;
using GasStation.Application.Common;
using GasStation.Domain.Entities;

namespace GasStation.Application.Treasury;

/// <summary>A branch named in a money record, with both spellings for the UI.</summary>
public sealed record BranchRefDto(Guid Id, string Code, string Name, string? NameAr);

// ---------- Bank book ----------

public sealed record BankAccountDto(
    Guid Id, Guid BranchId, string BankName, string AccountName, string? AccountNumber, bool IsActive, decimal Balance);

public sealed record CreateBankAccountRequest(
    Guid BranchId, string BankName, string AccountName, string? AccountNumber, decimal OpeningBalance, DateTime? OpeningDate);

public sealed record UpdateBankAccountRequest(string BankName, string AccountName, string? AccountNumber, bool IsActive);

public sealed record BankEntryDto(
    Guid Id, BankEntryKind Kind, decimal Amount, DateTime OccurredAt, string? Reference, string? Note, string By,
    Guid? SupplierPaymentId, Guid? ExpenseId, Guid? BranchTransferId);

public sealed record BankBookDto(BankAccountDto Account, decimal InThisMonth, decimal OutThisMonth, PagedResult<BankEntryDto> Entries);

public sealed record BankEntryQuery : PageQuery
{
    public BankEntryKind? Kind { get; init; }
}

/// <summary>A bank line entered by hand. Amount is positive; the kind says which way it goes.</summary>
public sealed record RecordBankEntryRequest(BankEntryKind Kind, decimal Amount, DateTime? OccurredAt, string? Reference, string? Note);

public interface IBankService
{
    Task<IReadOnlyList<BankAccountDto>> ListAsync(Guid branchId, CancellationToken ct = default);
    Task<BankAccountDto> CreateAsync(CreateBankAccountRequest request, CancellationToken ct = default);
    Task<BankAccountDto> UpdateAsync(Guid id, UpdateBankAccountRequest request, CancellationToken ct = default);
    Task<BankBookDto> GetBookAsync(Guid id, BankEntryQuery query, CancellationToken ct = default);
    Task<BankEntryDto> RecordAsync(Guid id, RecordBankEntryRequest request, CancellationToken ct = default);
}

// ---------- Branch transfers ----------

public sealed record CreateBranchTransferRequest(
    Guid FromBranchId, Guid ToBranchId, decimal Amount, Guid? FromBankAccountId, Guid? ToBankAccountId, DateTime? OccurredAt,
    string? Reference, string? Note);

public sealed record BranchTransferDto(
    Guid Id, string Number, BranchTransferKind Kind, BranchTransferStatus Status, BranchRefDto From, BranchRefDto To, decimal Amount,
    DateTime OccurredAt, string? FromAccount, string? ToAccount, Guid? SupplierPaymentId, string? Reference, string? Note, string By,
    DateTime CreatedAt, string? DecidedBy, DateTime? DecidedAt, string? RejectReason, bool CanDecide, bool CanCancel);

public sealed record BranchTransferQuery : PageQuery
{
    /// <summary>Only transfers into or out of this branch.</summary>
    public Guid? BranchId { get; init; }
    public BranchTransferStatus? Status { get; init; }
}

/// <summary>Debtor owes creditor this much, after every approved transfer between the two.</summary>
public sealed record BranchDebtDto(BranchRefDto Debtor, BranchRefDto Creditor, decimal Amount);

public sealed record BranchPositionDto(
    BranchRefDto Branch, decimal Cash, decimal Bank, decimal OwedToBranch, decimal OwedByBranch, int PendingTransfers);

/// <summary>Where the money is: cash and bank per branch, and what the branches owe one another.</summary>
public sealed record MoneyPositionDto(
    IReadOnlyList<BranchPositionDto> Branches, decimal TotalCash, decimal TotalBank, IReadOnlyList<BranchDebtDto> Debts, int PendingApprovals);

/// <summary>A branch a transfer can go to, with the bank accounts it can arrive in.</summary>
public sealed record TransferDestinationDto(BranchRefDto Branch, IReadOnlyList<BankAccountOptionDto> BankAccounts);

public sealed record BankAccountOptionDto(Guid Id, string BankName, string AccountName);

public interface IBranchTransferService
{
    Task<PagedResult<BranchTransferDto>> ListAsync(BranchTransferQuery query, CancellationToken ct = default);
    Task<BranchTransferDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<BranchTransferDto> CreateAsync(CreateBranchTransferRequest request, CancellationToken ct = default);
    Task<BranchTransferDto> ApproveAsync(Guid id, CancellationToken ct = default);
    Task<BranchTransferDto> RejectAsync(Guid id, string reason, CancellationToken ct = default);
    Task<BranchTransferDto> CancelAsync(Guid id, CancellationToken ct = default);
    Task<MoneyPositionDto> PositionAsync(CancellationToken ct = default);
    Task<IReadOnlyList<TransferDestinationDto>> DestinationsAsync(CancellationToken ct = default);
}

// ---------- Validation ----------

public sealed class CreateBankAccountRequestValidator : AbstractValidator<CreateBankAccountRequest>
{
    public CreateBankAccountRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.BankName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.AccountName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.AccountNumber).MaximumLength(34);
        RuleFor(x => x.OpeningBalance).InclusiveBetween(-100_000_000m, 100_000_000m);
    }
}

public sealed class UpdateBankAccountRequestValidator : AbstractValidator<UpdateBankAccountRequest>
{
    public UpdateBankAccountRequestValidator()
    {
        RuleFor(x => x.BankName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.AccountName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.AccountNumber).MaximumLength(34);
    }
}

public sealed class RecordBankEntryRequestValidator : AbstractValidator<RecordBankEntryRequest>
{
    public RecordBankEntryRequestValidator()
    {
        RuleFor(x => x.Kind).Must(k => Ledgers.ManualBankKinds.Contains(k))
            .WithMessage("Choose card settlement, cash withdrawal, bank charge, other money in or other money out.");
        RuleFor(x => x.Amount).GreaterThan(0).LessThanOrEqualTo(100_000_000m);
        RuleFor(x => x.Reference).MaximumLength(50);
        RuleFor(x => x.Note).MaximumLength(300);
        RuleFor(x => x.Note).NotEmpty().When(x => x.Kind is BankEntryKind.OtherIn or BankEntryKind.OtherOut)
            .WithMessage("Say what the money is for.");
    }
}

public sealed class CreateBranchTransferRequestValidator : AbstractValidator<CreateBranchTransferRequest>
{
    public CreateBranchTransferRequestValidator()
    {
        RuleFor(x => x.FromBranchId).NotEmpty();
        RuleFor(x => x.ToBranchId).NotEmpty().NotEqual(x => x.FromBranchId).WithMessage("Choose a different branch to send to.");
        RuleFor(x => x.Amount).GreaterThan(0).LessThanOrEqualTo(100_000_000m);
        RuleFor(x => x.Reference).MaximumLength(50);
        RuleFor(x => x.Note).MaximumLength(300);
    }
}
