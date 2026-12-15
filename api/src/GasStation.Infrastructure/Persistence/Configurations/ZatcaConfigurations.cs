using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GasStation.Infrastructure.Persistence.Configurations;

public sealed class ZatcaDeviceConfiguration : IEntityTypeConfiguration<ZatcaDevice>
{
    public void Configure(EntityTypeBuilder<ZatcaDevice> b)
    {
        b.Property(x => x.Environment).HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.CommonName).HasMaxLength(64);
        b.Property(x => x.SerialNumber).HasMaxLength(200);
        b.Property(x => x.InvoiceTypes).HasMaxLength(4);
        b.Property(x => x.PrivateKeyEncrypted).HasMaxLength(1000);
        b.Property(x => x.CsrPem).HasMaxLength(4000);
        b.Property(x => x.ComplianceToken).HasMaxLength(8000);
        b.Property(x => x.ComplianceSecretEncrypted).HasMaxLength(500);
        b.Property(x => x.ComplianceRequestId).HasMaxLength(50);
        b.Property(x => x.ProductionToken).HasMaxLength(8000);
        b.Property(x => x.ProductionSecretEncrypted).HasMaxLength(500);
        b.Property(x => x.ProductionRequestId).HasMaxLength(50);
        b.Property(x => x.LastInvoiceHash).HasMaxLength(64);
        b.Property(x => x.LastError).HasMaxLength(1000);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => new { x.BranchId, x.Status });
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ZatcaDocumentConfiguration : IEntityTypeConfiguration<ZatcaDocument>
{
    public void Configure(EntityTypeBuilder<ZatcaDocument> b)
    {
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Number).HasMaxLength(50);
        b.Property(x => x.InvoiceHash).HasMaxLength(64);
        b.Property(x => x.PreviousHash).HasMaxLength(100);
        b.Property(x => x.QrCode).HasMaxLength(2000);
        b.Property(x => x.Messages).HasMaxLength(8000);
        // One counter value per unit and one document of each type per sale, so a retry can never double-issue.
        b.HasIndex(x => new { x.DeviceId, x.Icv }).IsUnique();
        b.HasIndex(x => new { x.SaleInvoiceId, x.Type }).IsUnique();
        b.HasIndex(x => x.Uuid).IsUnique();
        b.HasIndex(x => new { x.Status, x.NextAttemptAt });
        b.HasIndex(x => new { x.BranchId, x.Status });
        b.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.SaleInvoice).WithMany().HasForeignKey(x => x.SaleInvoiceId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}
