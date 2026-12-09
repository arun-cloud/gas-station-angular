using FluentValidation;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Sales;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Reconciliation;

public enum StockFlag
{
    Ok = 0,
    Loss = 1,
    Gain = 2,
}

public sealed record WetStockPeriodDto(
    Guid TankId, int TankNumber, FuelProductDto FuelProduct, DateTime From, DateTime To,
    decimal OpeningLitres, decimal DeliveredLitres, decimal SoldLitres, decimal ExpectedLitres, decimal ClosingLitres,
    decimal VarianceLitres, decimal? VariancePercent, decimal WaterLitres, StockFlag Flag);

public sealed record DayShiftDto(
    Guid Id, int Number, ShiftStatus Status, decimal? ExpectedCash, decimal? CountedCash, decimal? CashVariance,
    decimal MeterLitres, decimal InvoicedLitres);

public sealed record DayReconciliationDto(
    Guid BranchId, DateOnly BusinessDay, bool IsClosed, DateTime? ClosedAt, string? ClosedBy, string? Notes,
    SalesSummaryDto Sales, IReadOnlyList<DayShiftDto> Shifts,
    decimal MeterLitres, decimal InvoicedLitres, decimal UnbilledLitres,
    decimal ExpectedCash, decimal CountedCash, decimal CashVariance, decimal BankedAmount,
    decimal DeliveredLitres, int Deliveries, IReadOnlyList<WetStockPeriodDto> WetStock,
    IReadOnlyList<string> Blockers, decimal WetStockTolerancePercent);

public sealed record CloseDayRequest(Guid BranchId, DateOnly BusinessDay, string? Notes);

public sealed record DayCloseListItemDto(DateOnly BusinessDay, DateTime ClosedAt, string ClosedBy, int InvoiceCount, decimal SalesTotal, decimal CashVariance);

public interface IReconciliationService
{
    Task<IReadOnlyList<WetStockPeriodDto>> WetStockAsync(Guid branchId, Guid? tankId, DateOnly from, DateOnly to, CancellationToken ct = default);
    /// <summary>Wet stock for system jobs (notification scan). No user, so no branch access check: never expose through the API.</summary>
    Task<IReadOnlyList<WetStockPeriodDto>> WetStockForSystemAsync(Guid branchId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);
    Task<DayReconciliationDto> DayAsync(Guid branchId, DateOnly? day, CancellationToken ct = default);
    Task<DayReconciliationDto> CloseDayAsync(CloseDayRequest request, CancellationToken ct = default);
    Task<PagedResult<DayCloseListItemDto>> ClosedDaysAsync(Guid branchId, PageQuery page, CancellationToken ct = default);
}

public sealed class CloseDayRequestValidator : AbstractValidator<CloseDayRequest>
{
    public CloseDayRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}

/// <summary>Business days that are reconciled and closed cannot take new sales, voids or shifts.</summary>
public static class DayLock
{
    public static async Task EnsureOpenAsync(IAppDbContext db, Guid branchId, DateOnly day, CancellationToken ct)
    {
        if (await db.DayCloses.AnyAsync(d => d.BranchId == branchId && d.BusinessDay == day, ct))
            throw new BusinessRuleException($"Business day {day:yyyy-MM-dd} is closed at this branch.");
    }
}
