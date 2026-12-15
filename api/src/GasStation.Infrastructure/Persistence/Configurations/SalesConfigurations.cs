using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GasStation.Infrastructure.Persistence.Configurations;

public sealed class SaleInvoiceConfiguration : IEntityTypeConfiguration<SaleInvoice>
{
    public void Configure(EntityTypeBuilder<SaleInvoice> b)
    {
        b.Property(x => x.Number).HasMaxLength(40);
        b.Property(x => x.InvoiceHash).HasMaxLength(64);
        b.Property(x => x.PreviousHash).HasMaxLength(100);
        b.HasIndex(x => new { x.BranchId, x.Number }).IsUnique();
        b.HasIndex(x => new { x.BranchId, x.ClientReference }).IsUnique();
        b.HasIndex(x => new { x.BranchId, x.BusinessDay });
        b.HasIndex(x => new { x.BranchId, x.IssuedAt });
        b.HasIndex(x => x.CashierId);
        b.HasIndex(x => x.ShiftId);
        b.HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.CustomerName).HasMaxLength(200);
        b.Property(x => x.CustomerVatNumber).HasMaxLength(15);
        b.Property(x => x.CustomerStreet).HasMaxLength(200);
        b.Property(x => x.CustomerBuildingNumber).HasMaxLength(4);
        b.Property(x => x.CustomerDistrict).HasMaxLength(100);
        b.Property(x => x.CustomerCity).HasMaxLength(100);
        b.Property(x => x.CustomerPostalCode).HasMaxLength(5);
        b.Property(x => x.VoidReason).HasMaxLength(300);
        b.Property(x => x.VatRate).HasPrecision(5, 2);
        b.Property(x => x.NetTotal).HasPrecision(18, 2);
        b.Property(x => x.VatTotal).HasPrecision(18, 2);
        b.Property(x => x.GrandTotal).HasPrecision(18, 2);
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Payments).WithOne().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SaleInvoiceLineConfiguration : IEntityTypeConfiguration<SaleInvoiceLine>
{
    public void Configure(EntityTypeBuilder<SaleInvoiceLine> b)
    {
        b.HasIndex(x => new { x.InvoiceId, x.LineNo }).IsUnique();
        b.HasIndex(x => x.TankId);
        b.Property(x => x.Description).HasMaxLength(200);
        b.Property(x => x.UnitPrice).HasPrecision(18, 3);
        b.Property(x => x.NetAmount).HasPrecision(18, 2);
        b.Property(x => x.VatAmount).HasPrecision(18, 2);
        b.Property(x => x.LineTotal).HasPrecision(18, 2);
        b.HasOne(x => x.Nozzle).WithMany().HasForeignKey(x => x.NozzleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Tank>().WithMany().HasForeignKey(x => x.TankId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.FuelProduct).WithMany().HasForeignKey(x => x.FuelProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SalePaymentConfiguration : IEntityTypeConfiguration<SalePayment>
{
    public void Configure(EntityTypeBuilder<SalePayment> b)
    {
        b.Property(x => x.Method).HasMaxLength(50);
        b.Property(x => x.Reference).HasMaxLength(100);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasIndex(x => x.Method);
    }
}

public sealed class InvoiceSequenceConfiguration : IEntityTypeConfiguration<InvoiceSequence>
{
    public void Configure(EntityTypeBuilder<InvoiceSequence> b)
    {
        b.HasKey(x => new { x.BranchId, x.Year });
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.LastHash).HasMaxLength(64);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Cascade);
    }
}
