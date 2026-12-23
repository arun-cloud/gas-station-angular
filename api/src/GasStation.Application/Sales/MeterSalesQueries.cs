using GasStation.Application.Common;
using GasStation.Application.Shifts;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Sales;

/// <summary>Meter sales of a period with how they were paid, for every report that also adds up till invoices.</summary>
public sealed record MeterSalesPeriod(IReadOnlyList<MeterSale> Lines, IReadOnlyList<(DateOnly Day, string Method, decimal Amount)> Payments);

public static class MeterSalesQueries
{
    public static async Task<MeterSalesPeriod> LoadAsync(IAppDbContext db, Guid branchId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var lines = await db.MeterSales.AsNoTracking().Include(m => m.FuelProduct)
            .Where(m => m.BranchId == branchId && m.BusinessDay >= from && m.BusinessDay <= to).ToListAsync(ct);
        if (lines.Count == 0) return new MeterSalesPeriod(lines, []);
        var cards = await db.Shifts.AsNoTracking()
            .Where(s => s.BranchId == branchId && s.BusinessDay >= from && s.BusinessDay <= to && s.MeterCardAmount != null)
            .Select(s => new { s.Id, s.BusinessDay, Card = s.MeterCardAmount!.Value }).ToListAsync(ct);
        var payments = cards.SelectMany(s => Payments(lines.Where(l => l.ShiftId == s.Id).Sum(l => l.Total), s.Card)
            .Select(p => (s.BusinessDay, p.Method, p.Amount))).ToList();
        return new MeterSalesPeriod(lines, payments);
    }

    /// <summary>Splits a shift's meter sales into card and cash; zero amounts are left out.</summary>
    public static IEnumerable<(string Method, decimal Amount)> Payments(decimal total, decimal card)
    {
        if (card != 0) yield return (PaymentMethods.Card, card);
        if (total - card != 0) yield return (PaymentMethods.Cash, total - card);
    }
}
