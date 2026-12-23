using GasStation.Application.Common;
using GasStation.Domain.Entities;
using GasStation.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IAppDbContext
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<CompanySettings> CompanySettings => Set<CompanySettings>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<UserBranch> UserBranches => Set<UserBranch>();
    public DbSet<ReferenceDataCategory> ReferenceDataCategories => Set<ReferenceDataCategory>();
    public DbSet<ReferenceDataValue> ReferenceDataValues => Set<ReferenceDataValue>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<FuelProduct> FuelProducts => Set<FuelProduct>();
    public DbSet<Tank> Tanks => Set<Tank>();
    public DbSet<Dispenser> Dispensers => Set<Dispenser>();
    public DbSet<Nozzle> Nozzles => Set<Nozzle>();
    public DbSet<FuelPrice> FuelPrices => Set<FuelPrice>();
    public DbSet<CalibrationRecord> CalibrationRecords => Set<CalibrationRecord>();
    public DbSet<SaleInvoice> SaleInvoices => Set<SaleInvoice>();
    public DbSet<SaleInvoiceLine> SaleInvoiceLines => Set<SaleInvoiceLine>();
    public DbSet<SalePayment> SalePayments => Set<SalePayment>();
    public DbSet<InvoiceSequence> InvoiceSequences => Set<InvoiceSequence>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<ShiftNozzleReading> ShiftNozzleReadings => Set<ShiftNozzleReading>();
    public DbSet<MeterSale> MeterSales => Set<MeterSale>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();
    public DbSet<MaintenanceLog> MaintenanceLogs => Set<MaintenanceLog>();
    public DbSet<TankDip> TankDips => Set<TankDip>();
    public DbSet<FuelDelivery> FuelDeliveries => Set<FuelDelivery>();
    public DbSet<DayClose> DayCloses => Set<DayClose>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<SupplierInvoice> SupplierInvoices => Set<SupplierInvoice>();
    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<SupplierPaymentAllocation> SupplierPaymentAllocations => Set<SupplierPaymentAllocation>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<BankEntry> BankEntries => Set<BankEntry>();
    public DbSet<BranchTransfer> BranchTransfers => Set<BranchTransfer>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationRead> NotificationReads => Set<NotificationRead>();
    public DbSet<ZatcaDevice> ZatcaDevices => Set<ZatcaDevice>();
    public DbSet<BranchAutomation> BranchAutomations => Set<BranchAutomation>();
    public DbSet<ZatcaDocument> ZatcaDocuments => Set<ZatcaDocument>();

    public void DiscardChanges() => ChangeTracker.Clear();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Money and quantities are always decimal, never float. Default precision; override per property where needed.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 3);
        configurationBuilder.Properties<string>().HaveMaxLength(256);
    }
}
