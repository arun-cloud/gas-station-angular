using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GasStation.Infrastructure.Persistence.Configurations;

public sealed class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public void Configure(EntityTypeBuilder<Shift> b)
    {
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.BranchId, x.BusinessDay, x.Number }).IsUnique();
        // At most one open shift per branch. Bracket quoting works on both SQL Server and SQLite.
        b.HasIndex(x => x.BranchId).IsUnique().HasFilter("[Status] = 'Open'").HasDatabaseName("IX_Shifts_OneOpenPerBranch");
        b.HasIndex(x => new { x.BranchId, x.OpenedAt });
        b.Property(x => x.OpeningFloat).HasPrecision(18, 2);
        b.Property(x => x.ExpectedCash).HasPrecision(18, 2);
        b.Property(x => x.CountedCash).HasPrecision(18, 2);
        b.Property(x => x.CashVariance).HasPrecision(18, 2);
        b.Property(x => x.CardTotal).HasPrecision(18, 2);
        b.Property(x => x.MeterCardAmount).HasPrecision(18, 2);
        b.Property(x => x.OpeningNotes).HasMaxLength(500);
        b.Property(x => x.ClosingNotes).HasMaxLength(500);
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Readings).WithOne().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ShiftNozzleReadingConfiguration : IEntityTypeConfiguration<ShiftNozzleReading>
{
    public void Configure(EntityTypeBuilder<ShiftNozzleReading> b)
    {
        b.HasIndex(x => new { x.ShiftId, x.NozzleId }).IsUnique();
        b.HasIndex(x => x.NozzleId);
        b.HasOne(x => x.Nozzle).WithMany().HasForeignKey(x => x.NozzleId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class MeterSaleConfiguration : IEntityTypeConfiguration<MeterSale>
{
    public void Configure(EntityTypeBuilder<MeterSale> b)
    {
        // One line per nozzle and shift; also stops two tills closing the same shift at once.
        b.HasIndex(x => new { x.ShiftId, x.NozzleId }).IsUnique();
        b.HasIndex(x => new { x.BranchId, x.BusinessDay });
        b.HasIndex(x => new { x.TankId, x.SoldAt });
        b.Property(x => x.UnitPrice).HasPrecision(18, 4);
        b.Property(x => x.NetAmount).HasPrecision(18, 2);
        b.Property(x => x.VatAmount).HasPrecision(18, 2);
        b.Property(x => x.Total).HasPrecision(18, 2);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Nozzle>().WithMany().HasForeignKey(x => x.NozzleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Tank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.FuelProduct).WithMany().HasForeignKey(x => x.FuelProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CashMovementConfiguration : IEntityTypeConfiguration<CashMovement>
{
    public void Configure(EntityTypeBuilder<CashMovement> b)
    {
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.BankName).HasMaxLength(100);
        b.Property(x => x.Reference).HasMaxLength(50);
        b.Property(x => x.Note).HasMaxLength(300);
        b.HasIndex(x => new { x.BranchId, x.OccurredAt });
        b.HasIndex(x => new { x.ShiftId, x.Kind });
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.BranchTransferId);
        b.HasOne<BranchTransfer>().WithMany().HasForeignKey(x => x.BranchTransferId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class MaintenanceLogConfiguration : IEntityTypeConfiguration<MaintenanceLog>
{
    public void Configure(EntityTypeBuilder<MaintenanceLog> b)
    {
        b.Property(x => x.Title).HasMaxLength(150);
        b.Property(x => x.Description).HasMaxLength(2000);
        b.Property(x => x.Resolution).HasMaxLength(2000);
        b.Property(x => x.Vendor).HasMaxLength(150);
        b.Property(x => x.Cost).HasPrecision(18, 2);
        b.Property(x => x.Severity).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.BranchId, x.Status });
        b.HasIndex(x => x.DispenserId);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Dispenser).WithMany().HasForeignKey(x => x.DispenserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Tank).WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
    }
}
