using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GasStation.Infrastructure.Persistence.Configurations;

public sealed class TankDipConfiguration : IEntityTypeConfiguration<TankDip>
{
    public void Configure(EntityTypeBuilder<TankDip> b)
    {
        b.HasIndex(x => new { x.TankId, x.MeasuredAt });
        b.HasIndex(x => new { x.BranchId, x.MeasuredAt });
        b.Property(x => x.DipHeightMm).HasPrecision(8, 1);
        b.Property(x => x.Note).HasMaxLength(300);
        b.HasOne(x => x.Tank).WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class FuelDeliveryConfiguration : IEntityTypeConfiguration<FuelDelivery>
{
    public void Configure(EntityTypeBuilder<FuelDelivery> b)
    {
        b.Property(x => x.DeliveryNoteNumber).HasMaxLength(50);
        b.HasIndex(x => new { x.BranchId, x.DeliveryNoteNumber }).IsUnique();
        b.HasIndex(x => new { x.TankId, x.DeliveredAt });
        b.HasIndex(x => new { x.BranchId, x.DeliveredAt });
        b.HasIndex(x => x.SupplierId);
        b.HasIndex(x => x.PurchaseOrderId);
        b.Property(x => x.TruckPlate).HasMaxLength(20);
        b.Property(x => x.DriverName).HasMaxLength(100);
        b.Property(x => x.Note).HasMaxLength(300);
        b.Property(x => x.UnitCost).HasPrecision(18, 4);
        b.HasOne(x => x.Tank).WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class DayCloseConfiguration : IEntityTypeConfiguration<DayClose>
{
    public void Configure(EntityTypeBuilder<DayClose> b)
    {
        b.HasIndex(x => new { x.BranchId, x.BusinessDay }).IsUnique();
        b.Property(x => x.SalesTotal).HasPrecision(18, 2);
        b.Property(x => x.CashVariance).HasPrecision(18, 2);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}
