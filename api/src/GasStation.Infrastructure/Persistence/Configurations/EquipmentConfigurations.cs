using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GasStation.Infrastructure.Persistence.Configurations;

public sealed class FuelProductConfiguration : IEntityTypeConfiguration<FuelProduct>
{
    public void Configure(EntityTypeBuilder<FuelProduct> b)
    {
        b.Property(x => x.Code).HasMaxLength(30);
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.NameAr).HasMaxLength(100);
        b.Property(x => x.ColorHex).HasMaxLength(7).IsFixedLength();
    }
}

public sealed class TankConfiguration : IEntityTypeConfiguration<Tank>
{
    public void Configure(EntityTypeBuilder<Tank> b)
    {
        b.HasIndex(x => new { x.BranchId, x.Number }).IsUnique();
        b.HasIndex(x => new { x.BranchId, x.IsActive });
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.FuelProduct).WithMany().HasForeignKey(x => x.FuelProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class DispenserConfiguration : IEntityTypeConfiguration<Dispenser>
{
    public void Configure(EntityTypeBuilder<Dispenser> b)
    {
        b.HasIndex(x => new { x.BranchId, x.Number }).IsUnique();
        b.Property(x => x.Model).HasMaxLength(100);
        b.Property(x => x.SerialNumber).HasMaxLength(100);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class NozzleConfiguration : IEntityTypeConfiguration<Nozzle>
{
    public void Configure(EntityTypeBuilder<Nozzle> b)
    {
        b.HasIndex(x => new { x.DispenserId, x.Number }).IsUnique();
        b.HasIndex(x => x.TankId);
        b.HasOne(x => x.Dispenser).WithMany(d => d.Nozzles).HasForeignKey(x => x.DispenserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Tank).WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class FuelPriceConfiguration : IEntityTypeConfiguration<FuelPrice>
{
    public void Configure(EntityTypeBuilder<FuelPrice> b)
    {
        // One price per fuel per branch per start time; the lookup "latest price at time T" uses this index.
        b.HasIndex(x => new { x.BranchId, x.FuelProductId, x.EffectiveFrom }).IsUnique();
        b.Property(x => x.Note).HasMaxLength(300);
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.FuelProduct).WithMany().HasForeignKey(x => x.FuelProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CalibrationRecordConfiguration : IEntityTypeConfiguration<CalibrationRecord>
{
    public void Configure(EntityTypeBuilder<CalibrationRecord> b)
    {
        b.HasIndex(x => new { x.NozzleId, x.CalibratedAt });
        b.Property(x => x.VariancePercent).HasPrecision(9, 3);
        b.Property(x => x.TolerancePercent).HasPrecision(5, 2);
        b.Property(x => x.Result).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.PerformedBy).HasMaxLength(150);
        b.Property(x => x.CertificateNumber).HasMaxLength(60);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.HasOne(x => x.Nozzle).WithMany().HasForeignKey(x => x.NozzleId).OnDelete(DeleteBehavior.Restrict);
    }
}
