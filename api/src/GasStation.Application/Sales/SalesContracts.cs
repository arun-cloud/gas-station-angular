using FluentValidation;
using GasStation.Application.Common;
using GasStation.Domain.Entities;

namespace GasStation.Application.Sales;

public sealed record SaleLineRequest(Guid NozzleId, decimal? Quantity, decimal? Amount);
public sealed record SalePaymentRequest(string Method, decimal Amount, string? Reference);

/// <summary>Each line gives either litres (Quantity) or money (Amount), not both.</summary>
public sealed record CreateSaleRequest(
    Guid BranchId, Guid ClientReference, IReadOnlyList<SaleLineRequest> Lines, IReadOnlyList<SalePaymentRequest> Payments,
    string? CustomerName, string? CustomerVatNumber, BuyerAddressRequest? CustomerAddress = null);

/// <summary>Buyer national address for a tax (B2B) invoice. Required once ZATCA phase 2 is on for the branch.</summary>
public sealed record BuyerAddressRequest(string? Street, string? BuildingNumber, string? District, string? City, string? PostalCode);

public sealed record VoidSaleRequest(string Reason);

public sealed record SaleLineDto(
    int LineNo, Guid NozzleId, int DispenserNumber, int NozzleNumber, Guid FuelProductId, string FuelCode, string Description,
    decimal Quantity, decimal UnitPrice, decimal NetAmount, decimal VatAmount, decimal LineTotal);

public sealed record SalePaymentDto(string Method, decimal Amount, string? Reference);

public sealed record SaleDto(
    Guid Id, Guid BranchId, string BranchCode, string Number, DateTime IssuedAt, DateOnly BusinessDay, InvoiceKind Kind,
    InvoiceStatus Status, Guid CashierId, string CashierName, string? CustomerName, string? CustomerVatNumber,
    decimal VatRate, bool PricesIncludeVat, decimal NetTotal, decimal VatTotal, decimal GrandTotal,
    DateTime? VoidedAt, string? VoidReason, IReadOnlyList<SaleLineDto> Lines, IReadOnlyList<SalePaymentDto> Payments,
    SellerDto Seller, string QrCode, BuyerAddressRequest? CustomerAddress = null, SaleEInvoiceDto? EInvoice = null);

/// <summary>
/// ZATCA phase 2 state of a sale. <see cref="QrCode"/> replaces the phase 1 QR on the printed invoice; for a standard
/// invoice it is ZATCA's own and arrives once the invoice is cleared.
/// </summary>
public sealed record SaleEInvoiceDto(
    Guid DocumentId, ZatcaDocumentStatus Status, long Icv, Guid Uuid, string? QrCode,
    Guid? CreditNoteId, ZatcaDocumentStatus? CreditNoteStatus);

public sealed record SellerDto(string Name, string? NameAr, string VatNumber, string? Address, string BranchName, string? BranchNameAr);

public sealed record SaleListItemDto(
    Guid Id, string Number, DateTime IssuedAt, DateOnly BusinessDay, InvoiceKind Kind, InvoiceStatus Status,
    string CashierName, string Fuels, decimal Litres, decimal GrandTotal, string PaymentMethods);

public sealed record SaleQuery : PageQuery
{
    public Guid BranchId { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public InvoiceStatus? Status { get; init; }
    public string? PaymentMethod { get; init; }
}

public sealed record SalesTotalsDto(int Count, decimal Litres, decimal Net, decimal Vat, decimal Total);
public sealed record FuelTotalDto(Guid FuelProductId, string FuelCode, decimal Litres, decimal Total);
public sealed record PaymentTotalDto(string Method, decimal Amount);
public sealed record SalesSummaryDto(DateOnly From, DateOnly To, SalesTotalsDto Totals, IReadOnlyList<FuelTotalDto> ByFuel, IReadOnlyList<PaymentTotalDto> ByPayment, int Voided);

public interface ISalesService
{
    Task<SaleDto> CreateAsync(CreateSaleRequest request, CancellationToken ct = default);
    Task<SaleDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<PagedResult<SaleListItemDto>> ListAsync(SaleQuery query, CancellationToken ct = default);
    Task<SalesSummaryDto> SummaryAsync(Guid branchId, DateOnly? from, DateOnly? to, CancellationToken ct = default);
    Task<SaleDto> VoidAsync(Guid id, VoidSaleRequest request, CancellationToken ct = default);
}

/// <summary>Who wrote a sale, resolved outside the Application layer (users live in Identity).</summary>
public interface IUserDirectory
{
    Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
}

public sealed class CreateSaleRequestValidator : AbstractValidator<CreateSaleRequest>
{
    public CreateSaleRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.ClientReference).NotEmpty();
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 10).WithMessage("A sale can have at most 10 lines.");
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.NozzleId).NotEmpty();
            line.RuleFor(l => l).Must(l => (l.Quantity is not null) ^ (l.Amount is not null))
                .WithMessage("Enter litres or an amount, not both.").OverridePropertyName("quantity");
            line.RuleFor(l => l.Quantity).GreaterThan(0).LessThanOrEqualTo(10000).When(l => l.Quantity is not null);
            line.RuleFor(l => l.Amount).GreaterThan(0).LessThanOrEqualTo(100000).When(l => l.Amount is not null);
        });
        RuleFor(x => x.Payments).NotEmpty().WithMessage("Choose how the customer paid.");
        RuleForEach(x => x.Payments).ChildRules(p =>
        {
            p.RuleFor(x => x.Method).NotEmpty().MaximumLength(50);
            p.RuleFor(x => x.Amount).GreaterThan(0);
            p.RuleFor(x => x.Reference).MaximumLength(100);
        });
        RuleFor(x => x.CustomerName).MaximumLength(200);
        RuleFor(x => x.CustomerVatNumber).Matches(@"^3\d{13}3$").When(x => !string.IsNullOrWhiteSpace(x.CustomerVatNumber))
            .WithMessage("VAT number must be 15 digits, starting and ending with 3.");
        RuleFor(x => x.CustomerName).NotEmpty().When(x => !string.IsNullOrWhiteSpace(x.CustomerVatNumber))
            .WithMessage("A tax invoice needs the customer's name.");
        RuleFor(x => x.CustomerAddress!).ChildRules(a =>
        {
            a.RuleFor(x => x.Street).MaximumLength(200);
            a.RuleFor(x => x.District).MaximumLength(100);
            a.RuleFor(x => x.City).MaximumLength(100);
            a.RuleFor(x => x.BuildingNumber).Matches("^[0-9]{4}$").When(x => !string.IsNullOrWhiteSpace(x.BuildingNumber))
                .WithMessage("Building number is 4 digits.");
            a.RuleFor(x => x.PostalCode).Matches("^[0-9]{5}$").When(x => !string.IsNullOrWhiteSpace(x.PostalCode))
                .WithMessage("Postal code is 5 digits.");
        }).When(x => x.CustomerAddress is not null);
    }
}

public sealed class VoidSaleRequestValidator : AbstractValidator<VoidSaleRequest>
{
    public VoidSaleRequestValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(300);
}
