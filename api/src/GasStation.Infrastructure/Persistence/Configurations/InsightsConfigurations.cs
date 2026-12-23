using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GasStation.Infrastructure.Persistence.Configurations;

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.HasIndex(x => x.OccurredAt);
        b.HasIndex(x => new { x.EntityType, x.EntityId });
        b.HasIndex(x => new { x.UserId, x.OccurredAt });
        b.HasIndex(x => new { x.BranchId, x.OccurredAt });
        b.Property(x => x.Action).HasMaxLength(20);
        b.Property(x => x.EntityType).HasMaxLength(60);
        b.Property(x => x.EntityId).HasMaxLength(60);
        b.Property(x => x.Changes).HasMaxLength(-1);
    }
}

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.HasIndex(x => x.Key).IsUnique();
        b.HasIndex(x => new { x.BranchId, x.ResolvedAt, x.RaisedAt });
        b.Property(x => x.Key).HasMaxLength(120);
        b.Property(x => x.Params).HasMaxLength(1000);
        b.Property(x => x.Link).HasMaxLength(200);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Severity).HasConversion<string>().HasMaxLength(10);
        b.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class NotificationReadConfiguration : IEntityTypeConfiguration<NotificationRead>
{
    public void Configure(EntityTypeBuilder<NotificationRead> b)
    {
        b.HasKey(x => new { x.NotificationId, x.UserId });
        b.HasOne<Notification>().WithMany().HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class BranchAutomationConfiguration : IEntityTypeConfiguration<BranchAutomation>
{
    public void Configure(EntityTypeBuilder<BranchAutomation> b)
    {
        b.HasIndex(x => x.BranchId).IsUnique();
        b.Property(x => x.Recipients).HasMaxLength(1000);
        b.Property(x => x.Language).HasMaxLength(2);
        b.Property(x => x.LastError).HasMaxLength(300);
        b.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Cascade);
    }
}
