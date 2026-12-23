using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Common;

/// <summary>Unit of work over the business tables. Identity tables are kept in Infrastructure.</summary>
public interface IAppDbContext
{
    DbSet<Company> Companies { get; }
    DbSet<CompanySettings> CompanySettings { get; }
    DbSet<Branch> Branches { get; }
    DbSet<UserBranch> UserBranches { get; }
    DbSet<ReferenceDataCategory> ReferenceDataCategories { get; }
    DbSet<ReferenceDataValue> ReferenceDataValues { get; }
    DbSet<FuelProduct> FuelProducts { get; }
    DbSet<Tank> Tanks { get; }
    DbSet<Dispenser> Dispensers { get; }
    DbSet<Nozzle> Nozzles { get; }
    DbSet<FuelPrice> FuelPrices { get; }
    DbSet<CalibrationRecord> CalibrationRecords { get; }
    DbSet<SaleInvoice> SaleInvoices { get; }
    DbSet<SaleInvoiceLine> SaleInvoiceLines { get; }
    DbSet<SalePayment> SalePayments { get; }
    DbSet<InvoiceSequence> InvoiceSequences { get; }
    DbSet<Shift> Shifts { get; }
    DbSet<ShiftNozzleReading> ShiftNozzleReadings { get; }
    DbSet<MeterSale> MeterSales { get; }
    DbSet<CashMovement> CashMovements { get; }
    DbSet<MaintenanceLog> MaintenanceLogs { get; }
    DbSet<TankDip> TankDips { get; }
    DbSet<FuelDelivery> FuelDeliveries { get; }
    DbSet<DayClose> DayCloses { get; }
    DbSet<Supplier> Suppliers { get; }
    DbSet<PurchaseOrder> PurchaseOrders { get; }
    DbSet<PurchaseOrderLine> PurchaseOrderLines { get; }
    DbSet<SupplierInvoice> SupplierInvoices { get; }
    DbSet<SupplierPayment> SupplierPayments { get; }
    DbSet<Expense> Expenses { get; }
    DbSet<SupplierPaymentAllocation> SupplierPaymentAllocations { get; }
    DbSet<BankAccount> BankAccounts { get; }
    DbSet<BankEntry> BankEntries { get; }
    DbSet<BranchTransfer> BranchTransfers { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<NotificationRead> NotificationReads { get; }
    DbSet<BranchAutomation> BranchAutomations { get; }
    DbSet<ZatcaDevice> ZatcaDevices { get; }
    DbSet<ZatcaDocument> ZatcaDocuments { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Forget pending changes after a failed save so the operation can be retried cleanly.</summary>
    void DiscardChanges();
}
