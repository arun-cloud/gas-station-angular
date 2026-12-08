using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Companies;

/// <summary>
/// Single-company setup: the app manages one company with many branches.
/// </summary>
public sealed class CompanyService(IAppDbContext db) : ICompanyService
{
    public async Task<CompanyDto> GetAsync(CancellationToken ct = default) => Map(await LoadCompanyAsync(ct));

    public async Task<CompanyDto> UpdateAsync(UpdateCompanyRequest r, CancellationToken ct = default)
    {
        var company = await LoadCompanyAsync(ct);
        company.Name = r.Name.Trim();
        company.NameAr = r.NameAr?.Trim();
        company.VatNumber = r.VatNumber.Trim();
        company.CommercialRegistration = r.CommercialRegistration?.Trim();
        company.Address = r.Address?.Trim();
        company.City = r.City?.Trim();
        company.Phone = r.Phone?.Trim();
        company.Email = r.Email?.Trim();
        await db.SaveChangesAsync(ct);
        return Map(company);
    }

    public async Task<CompanySettingsDto> GetSettingsAsync(CancellationToken ct = default) =>
        Map(await LoadSettingsAsync(ct));

    public async Task<CompanySettingsDto> UpdateSettingsAsync(UpdateCompanySettingsRequest r, CancellationToken ct = default)
    {
        var s = await LoadSettingsAsync(ct);
        s.VatRate = decimal.Round(r.VatRate, 2);
        s.PricesIncludeVat = r.PricesIncludeVat;
        s.Currency = r.Currency;
        s.DefaultLanguage = r.DefaultLanguage;
        s.TimeZone = r.TimeZone;
        s.BusinessDayCutoff = TimeOnly.ParseExact(r.BusinessDayCutoff, "HH:mm");
        s.DateFormat = r.DateFormat;
        s.MoneyDecimals = r.MoneyDecimals;
        s.VolumeDecimals = r.VolumeDecimals;
        s.CalibrationTolerancePercent = decimal.Round(r.CalibrationTolerancePercent, 2);
        s.CalibrationIntervalDays = r.CalibrationIntervalDays;
        s.RequireOpenShiftForSales = r.RequireOpenShiftForSales;
        s.CashVarianceTolerance = decimal.Round(r.CashVarianceTolerance, 2);
        s.WetStockTolerancePercent = decimal.Round(r.WetStockTolerancePercent, 2);
        await db.SaveChangesAsync(ct);
        return Map(s);
    }

    private async Task<Company> LoadCompanyAsync(CancellationToken ct) =>
        await db.Companies.OrderBy(c => c.CreatedAt).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Company", "default");

    private async Task<CompanySettings> LoadSettingsAsync(CancellationToken ct)
    {
        var company = await LoadCompanyAsync(ct);
        var settings = await db.CompanySettings.FirstOrDefaultAsync(s => s.CompanyId == company.Id, ct);
        if (settings is not null) return settings;

        settings = new CompanySettings { CompanyId = company.Id };
        db.CompanySettings.Add(settings);
        await db.SaveChangesAsync(ct);
        return settings;
    }

    private static CompanyDto Map(Company c) => new(
        c.Id, c.Name, c.NameAr, c.VatNumber, c.CommercialRegistration, c.Address, c.City, c.Phone, c.Email, c.UpdatedAt);

    private static CompanySettingsDto Map(CompanySettings s) => new(
        s.VatRate, s.PricesIncludeVat, s.Currency, s.DefaultLanguage, s.TimeZone,
        s.BusinessDayCutoff.ToString("HH:mm"), s.DateFormat, s.MoneyDecimals, s.VolumeDecimals,
        s.CalibrationTolerancePercent, s.CalibrationIntervalDays, s.RequireOpenShiftForSales, s.CashVarianceTolerance, s.WetStockTolerancePercent, s.UpdatedAt);
}
