using FluentValidation;

namespace GasStation.Application.Companies;

public sealed record CompanyDto(
    Guid Id, string Name, string? NameAr, string VatNumber, string? CommercialRegistration,
    string? Address, string? City, string? Phone, string? Email, DateTime UpdatedAt);

public sealed record UpdateCompanyRequest(
    string Name, string? NameAr, string VatNumber, string? CommercialRegistration,
    string? Address, string? City, string? Phone, string? Email);

public sealed record CompanySettingsDto(
    decimal VatRate, bool PricesIncludeVat, string Currency, string DefaultLanguage, string TimeZone,
    string BusinessDayCutoff, string DateFormat, int MoneyDecimals, int VolumeDecimals,
    decimal CalibrationTolerancePercent, int CalibrationIntervalDays, bool RequireOpenShiftForSales,
    decimal CashVarianceTolerance, decimal WetStockTolerancePercent, DateTime UpdatedAt);

public sealed record UpdateCompanySettingsRequest(
    decimal VatRate, bool PricesIncludeVat, string Currency, string DefaultLanguage, string TimeZone,
    string BusinessDayCutoff, string DateFormat, int MoneyDecimals, int VolumeDecimals,
    decimal CalibrationTolerancePercent = 0.5m, int CalibrationIntervalDays = 180,
    bool RequireOpenShiftForSales = true, decimal CashVarianceTolerance = 5m, decimal WetStockTolerancePercent = 0.5m);

public interface ICompanyService
{
    Task<CompanyDto> GetAsync(CancellationToken ct = default);
    Task<CompanyDto> UpdateAsync(UpdateCompanyRequest request, CancellationToken ct = default);
    Task<CompanySettingsDto> GetSettingsAsync(CancellationToken ct = default);
    Task<CompanySettingsDto> UpdateSettingsAsync(UpdateCompanySettingsRequest request, CancellationToken ct = default);
}

public sealed class UpdateCompanyRequestValidator : AbstractValidator<UpdateCompanyRequest>
{
    public UpdateCompanyRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NameAr).MaximumLength(200);
        RuleFor(x => x.VatNumber).NotEmpty().Matches(@"^3\d{13}3$")
            .WithMessage("VAT number must be 15 digits, starting and ending with 3.");
        RuleFor(x => x.CommercialRegistration).MaximumLength(20);
        RuleFor(x => x.Address).MaximumLength(300);
        RuleFor(x => x.City).MaximumLength(100);
        RuleFor(x => x.Phone).MaximumLength(20);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).MaximumLength(256);
    }
}

public sealed class UpdateCompanySettingsRequestValidator : AbstractValidator<UpdateCompanySettingsRequest>
{
    private static readonly string[] Languages = ["ar", "en"];

    public UpdateCompanySettingsRequestValidator()
    {
        RuleFor(x => x.VatRate).InclusiveBetween(0m, 100m);
        RuleFor(x => x.CashVarianceTolerance).InclusiveBetween(0m, 10000m);
        RuleFor(x => x.WetStockTolerancePercent).InclusiveBetween(0m, 10m);
        RuleFor(x => x.Currency).NotEmpty().Length(3).Matches("^[A-Z]{3}$");
        RuleFor(x => x.DefaultLanguage).Must(l => Languages.Contains(l)).WithMessage("Language must be 'ar' or 'en'.");
        RuleFor(x => x.TimeZone).NotEmpty().Must(BeValidTimeZone).WithMessage("Unknown time zone.");
        RuleFor(x => x.BusinessDayCutoff).NotEmpty()
            .Must(v => TimeOnly.TryParseExact(v, "HH:mm", out _)).WithMessage("Cut-off must be in HH:mm format.");
        RuleFor(x => x.DateFormat).NotEmpty().MaximumLength(20);
        RuleFor(x => x.MoneyDecimals).InclusiveBetween(0, 4);
        RuleFor(x => x.VolumeDecimals).InclusiveBetween(0, 4);
        RuleFor(x => x.CalibrationTolerancePercent).InclusiveBetween(0.01m, 5m);
        RuleFor(x => x.CalibrationIntervalDays).InclusiveBetween(1, 1095);
    }

    private static bool BeValidTimeZone(string id) => TimeZoneInfo.TryFindSystemTimeZoneById(id, out _);
}
