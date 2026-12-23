using GasStation.Application.Common;
using GasStation.Domain.Entities;

namespace GasStation.Application.Insights;

// ---------- Audit log ----------

public sealed record AuditChange(string? Old, string? New);

public sealed record AuditLogDto(
    Guid Id, DateTime OccurredAt, Guid? UserId, string UserName, string Action, string EntityType, string EntityId, Guid? BranchId,
    IReadOnlyDictionary<string, AuditChange> Changes);

public sealed record AuditLogQuery : PageQuery
{
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public string? EntityType { get; init; }
    public string? Action { get; init; }
    public Guid? UserId { get; init; }
    public Guid? BranchId { get; init; }
}

public interface IAuditLogService
{
    Task<PagedResult<AuditLogDto>> ListAsync(AuditLogQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<string>> EntityTypesAsync(CancellationToken ct = default);
}

// ---------- Notifications ----------

public sealed record NotificationDto(
    Guid Id, Guid BranchId, NotificationKind Kind, NotificationSeverity Severity, IReadOnlyDictionary<string, string> Params, string Link,
    DateTime RaisedAt, DateTime? ResolvedAt, bool IsRead);

public sealed record NotificationQuery : PageQuery
{
    public Guid BranchId { get; init; }
    /// <summary>Include conditions that have since cleared.</summary>
    public bool IncludeResolved { get; init; }
}

public sealed record UnreadCountDto(int Count, int Critical);

public interface INotificationService
{
    Task<PagedResult<NotificationDto>> ListAsync(NotificationQuery query, CancellationToken ct = default);
    Task<UnreadCountDto> UnreadCountAsync(Guid branchId, CancellationToken ct = default);
    Task MarkReadAsync(Guid id, CancellationToken ct = default);
    Task MarkAllReadAsync(Guid branchId, CancellationToken ct = default);
    /// <summary>Raise new conditions and resolve cleared ones for a branch. Called by the background scan; no access check.</summary>
    Task<int> ScanAsync(Guid branchId, CancellationToken ct = default);
}

// ---------- Reports ----------

public sealed record DailySalesDto(DateOnly Day, int Invoices, decimal Litres, decimal Net, decimal Vat, decimal Total);
public sealed record FuelSalesDto(Guid FuelProductId, string FuelCode, string FuelName, string? FuelNameAr, decimal Litres, decimal Net, decimal Total);
public sealed record SalesReportDto(
    DateOnly From, DateOnly To, SalesTotalsReport Totals, IReadOnlyList<DailySalesDto> Days, IReadOnlyList<FuelSalesDto> ByFuel,
    IReadOnlyList<PaymentAmountDto> ByPayment);
public sealed record SalesTotalsReport(int Invoices, int Voided, decimal Litres, decimal Net, decimal Vat, decimal Total);
public sealed record PaymentAmountDto(string Method, decimal Amount);

public sealed record FuelMarginDto(
    Guid FuelProductId, string FuelCode, string FuelName, string? FuelNameAr, decimal Litres, decimal Revenue, decimal? UnitCost,
    decimal? Cost, decimal? Margin, decimal? MarginPerLitre);
public sealed record MarginReportDto(
    DateOnly From, DateOnly To, IReadOnlyList<FuelMarginDto> Fuels, decimal Revenue, decimal? FuelCost, decimal? GrossMargin, decimal Expenses,
    decimal? OperatingResult, bool CostsComplete);

public sealed record VatReportDto(
    DateOnly From, DateOnly To, decimal SalesNet, decimal OutputVat, decimal PurchasesNet, decimal PurchasesVat, decimal ExpensesNet,
    decimal ExpensesVat, decimal InputVat, decimal NetVatDue, int SimplifiedInvoices, int StandardInvoices);

public sealed record ReportQuery
{
    public Guid BranchId { get; init; }
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }
}

/// <summary>Book stock of one fuel over one business day. Adjusted is what dips with "reset book" added or removed.</summary>
public sealed record DailyFuelDto(Guid FuelProductId, decimal Opening, decimal Received, decimal Sold, decimal Adjusted, decimal Closing);
/// <summary>One business day: sales, money and closing balances. Other is every safe or bank line not shown elsewhere.</summary>
public sealed record DailyRowDto(
    DateOnly Day, bool ShiftOpen, decimal Litres, decimal Sales, decimal Card, decimal Cash, decimal CashVariance, decimal Expenses,
    decimal SupplierPayments, decimal Other, decimal SafeOpening, decimal SafeClosing, decimal BankOpening, decimal BankClosing,
    IReadOnlyList<DailyFuelDto> Fuels);
public sealed record DailyFuelNameDto(Guid Id, string Code, string Name, string? NameAr, string ColorHex);
public sealed record DailyReportDto(DateOnly From, DateOnly To, IReadOnlyList<DailyFuelNameDto> Fuels, IReadOnlyList<DailyRowDto> Days);

public interface IDailyReportService
{
    Task<DailyReportDto> GetAsync(ReportQuery query, CancellationToken ct = default);
    /// <summary>The same report without the branch access check. The caller checks access, or is a background job with no user.</summary>
    Task<DailyReportDto> BuildAsync(ReportQuery query, CancellationToken ct = default);
}

public interface IReportService
{
    Task<SalesReportDto> SalesAsync(ReportQuery query, CancellationToken ct = default);
    Task<MarginReportDto> MarginAsync(ReportQuery query, CancellationToken ct = default);
    Task<VatReportDto> VatAsync(ReportQuery query, CancellationToken ct = default);
}

// ---------- Dashboard ----------

public sealed record DaySalesPointDto(DateOnly Day, decimal Total, decimal Litres);
public sealed record TankLevelDto(Guid Id, int Number, string FuelCode, string FuelName, string? FuelNameAr, string ColorHex, decimal Level, decimal Capacity, decimal MinLevel);
public sealed record OpenShiftDto(Guid Id, int Number, DateTime OpenedAt);

public sealed record BranchDashboardDto(
    DateOnly Today, SalesTotalsReport TodaySales, IReadOnlyList<DaySalesPointDto> Last14Days, IReadOnlyList<TankLevelDto> Tanks,
    OpenShiftDto? OpenShift, UnreadCountDto Alerts, decimal? SafeBalance, decimal? Owed, decimal? Overdue, DateOnly? LastClosedDay,
    decimal? MonthExpenses);

public sealed record BranchOverviewDto(
    Guid BranchId, string Code, string Name, string? NameAr, decimal TodayTotal, decimal TodayLitres, bool ShiftOpen, int LowTanks,
    int ActiveAlerts, decimal Owed, DateOnly? LastClosedDay);

public interface IDashboardService
{
    Task<BranchDashboardDto> BranchAsync(Guid branchId, CancellationToken ct = default);
    Task<IReadOnlyList<BranchOverviewDto>> OverviewAsync(CancellationToken ct = default);
}
