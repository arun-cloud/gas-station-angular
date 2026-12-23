using FluentValidation;
using GasStation.Application.Branches;
using GasStation.Application.Calibration;
using GasStation.Application.Equipment;
using GasStation.Application.Pricing;
using GasStation.Application.Companies;
using GasStation.Application.ReferenceData;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Application.Cash;
using GasStation.Application.Maintenance;
using GasStation.Application.Stock;
using GasStation.Application.Reconciliation;
using GasStation.Application.Purchasing;
using GasStation.Application.Insights;
using Microsoft.Extensions.DependencyInjection;

namespace GasStation.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);
        services.AddScoped<ICompanyService, CompanyService>();
        services.AddScoped<IBranchService, BranchService>();
        services.AddScoped<IReferenceDataService, ReferenceDataService>();
        services.AddScoped<IFuelProductService, FuelProductService>();
        services.AddScoped<ITankService, TankService>();
        services.AddScoped<IDispenserService, DispenserService>();
        services.AddScoped<IFuelPriceService, FuelPriceService>();
        services.AddScoped<ICalibrationService, CalibrationService>();
        services.AddScoped<ISalesService, SalesService>();
        services.AddScoped<IShiftService, ShiftService>();
        services.AddScoped<ICashService, CashService>();
        services.AddScoped<IMaintenanceService, MaintenanceService>();
        services.AddScoped<IStockService, StockService>();
        services.AddScoped<IReconciliationService, ReconciliationService>();
        services.AddScoped<ISupplierService, SupplierService>();
        services.AddScoped<IPurchaseOrderService, PurchaseOrderService>();
        services.AddScoped<ISupplierInvoiceService, SupplierInvoiceService>();
        services.AddScoped<IExpenseService, ExpenseService>();
        services.AddScoped<ISupplierPaymentService, SupplierPaymentService>();
        services.AddScoped<Treasury.IBankService, Treasury.BankService>();
        services.AddScoped<Treasury.IBranchTransferService, Treasury.BranchTransferService>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IDailyReportService, DailyReportService>();
        services.AddScoped<Zatca.IZatcaMonitorService, Zatca.ZatcaMonitorService>();
        services.AddScoped<Zatca.Phase2.IZatcaInvoiceIssuer, Zatca.Phase2.ZatcaInvoiceIssuer>();
        services.AddScoped<Zatca.Phase2.IZatcaOnboardingService, Zatca.Phase2.ZatcaOnboardingService>();
        services.AddScoped<Zatca.Phase2.IZatcaDocumentService, Zatca.Phase2.ZatcaDocumentService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<Automation.IFuelOrderService, Automation.FuelOrderService>();
        services.AddScoped<Automation.IDailySummaryService, Automation.DailySummaryService>();
        services.AddScoped<Automation.IMorningReportService, Automation.MorningReportService>();
        return services;
    }
}
