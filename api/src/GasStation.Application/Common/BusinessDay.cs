using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Common;

/// <summary>
/// Converts instants to business days using the company time zone and cut-off.
/// Times before the cut-off belong to the previous day (a 04:00 cut-off keeps a night shift in one day).
/// </summary>
public static class BusinessDay
{
    public static DateOnly Of(DateTime utc, string timeZoneId, TimeOnly cutoff)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz);
        var day = DateOnly.FromDateTime(local);
        return TimeOnly.FromDateTime(local) < cutoff ? day.AddDays(-1) : day;
    }

    /// <summary>UTC start (inclusive) and end (exclusive) of a business day.</summary>
    public static (DateTime StartUtc, DateTime EndUtc) Window(DateOnly day, string timeZoneId, TimeOnly cutoff)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var startLocal = day.ToDateTime(cutoff, DateTimeKind.Unspecified);
        var start = TimeZoneInfo.ConvertTimeToUtc(startLocal, tz);
        var end = TimeZoneInfo.ConvertTimeToUtc(startLocal.AddDays(1), tz);
        return (start, end);
    }

    public static async Task<CompanySettings> LoadSettingsAsync(IAppDbContext db, CancellationToken ct) =>
        await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new CompanySettings();
}

/// <summary>VAT arithmetic. Money rounds to 2 decimals, half away from zero.</summary>
public static class Vat
{
    public static decimal Money(decimal v) => decimal.Round(v, 2, MidpointRounding.AwayFromZero);
    public static decimal Litres(decimal v) => decimal.Round(v, 3, MidpointRounding.AwayFromZero);

    /// <summary>Splits a line into net, VAT and total.</summary>
    public static (decimal Net, decimal Vat, decimal Total) Split(decimal quantity, decimal unitPrice, decimal ratePercent, bool priceIncludesVat)
    {
        var rate = ratePercent / 100m;
        if (priceIncludesVat)
        {
            var total = Money(quantity * unitPrice);
            var net = Money(total / (1 + rate));
            return (net, total - net, total);
        }
        var n = Money(quantity * unitPrice);
        var vat = Money(n * rate);
        return (n, vat, n + vat);
    }

    /// <summary>Litres a customer gets for a total amount (the "fill 50 riyals" case).</summary>
    public static decimal LitresForAmount(decimal amount, decimal unitPrice, decimal ratePercent, bool priceIncludesVat) =>
        Litres(priceIncludesVat ? amount / unitPrice : amount / (unitPrice * (1 + ratePercent / 100m)));
}
