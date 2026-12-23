using GasStation.Domain.Entities;
using GasStation.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GasStation.Infrastructure.Persistence.Configurations;

public sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> b)
    {
        b.Property(u => u.FullName).HasMaxLength(120).IsRequired();
        b.Property(u => u.Role).HasConversion<string>().HasMaxLength(20);
        b.Property(u => u.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(u => u.Status);
    }
}

public sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> b)
    {
        b.Property(c => c.Name).HasMaxLength(200);
        b.Property(c => c.NameAr).HasMaxLength(200);
        b.Property(c => c.VatNumber).HasMaxLength(15).IsFixedLength();
        b.HasIndex(c => c.VatNumber).IsUnique();
        b.Property(c => c.CommercialRegistration).HasMaxLength(20);
        b.Property(c => c.Address).HasMaxLength(300);
        b.Property(c => c.City).HasMaxLength(100);
        b.Property(c => c.Phone).HasMaxLength(20);
        b.HasOne(c => c.Settings).WithOne(s => s.Company).HasForeignKey<CompanySettings>(s => s.CompanyId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class CompanySettingsConfiguration : IEntityTypeConfiguration<CompanySettings>
{
    public void Configure(EntityTypeBuilder<CompanySettings> b)
    {
        b.HasIndex(s => s.CompanyId).IsUnique();
        b.Property(s => s.VatRate).HasPrecision(5, 2);
        b.Property(s => s.Currency).HasMaxLength(3).IsFixedLength();
        b.Property(s => s.DefaultLanguage).HasMaxLength(5);
        b.Property(s => s.TimeZone).HasMaxLength(64);
        b.Property(s => s.DateFormat).HasMaxLength(20);
        b.Property(s => s.CalibrationTolerancePercent).HasPrecision(5, 2);
        b.Property(s => s.CashVarianceTolerance).HasPrecision(18, 2);
        b.Property(s => s.WetStockTolerancePercent).HasPrecision(5, 2);
    }
}

public sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> b)
    {
        b.Property(x => x.Code).HasMaxLength(20);
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.Name).HasMaxLength(150);
        b.Property(x => x.NameAr).HasMaxLength(150);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.City).HasMaxLength(100);
        b.Property(x => x.BuildingNumber).HasMaxLength(4);
        b.Property(x => x.District).HasMaxLength(100);
        b.Property(x => x.PostalCode).HasMaxLength(5);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.SalesEntry).HasConversion<string>().HasMaxLength(20)
            .HasDefaultValue(SalesEntryMode.EverySale).HasSentinel(SalesEntryMode.EverySale);
        b.HasIndex(x => new { x.CompanyId, x.IsActive });
        b.HasOne(x => x.Company).WithMany(c => c.Branches).HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class UserBranchConfiguration : IEntityTypeConfiguration<UserBranch>
{
    public void Configure(EntityTypeBuilder<UserBranch> b)
    {
        b.HasKey(x => new { x.UserId, x.BranchId });
        b.HasIndex(x => x.BranchId);
        b.HasOne(x => x.Branch).WithMany(br => br.UserBranches).HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ReferenceDataCategoryConfiguration : IEntityTypeConfiguration<ReferenceDataCategory>
{
    public void Configure(EntityTypeBuilder<ReferenceDataCategory> b)
    {
        b.Property(x => x.Code).HasMaxLength(50);
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.Name).HasMaxLength(150);
        b.Property(x => x.NameAr).HasMaxLength(150);
        b.Property(x => x.Description).HasMaxLength(500);
    }
}

public sealed class ReferenceDataValueConfiguration : IEntityTypeConfiguration<ReferenceDataValue>
{
    public void Configure(EntityTypeBuilder<ReferenceDataValue> b)
    {
        b.Property(x => x.Code).HasMaxLength(50);
        b.Property(x => x.Name).HasMaxLength(150);
        b.Property(x => x.NameAr).HasMaxLength(150);
        b.HasIndex(x => new { x.CategoryId, x.Code }).IsUnique();
        b.HasOne(x => x.Category).WithMany(c => c.Values).HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.Property(x => x.TokenHash).HasMaxLength(64);
        b.Property(x => x.ReplacedByHash).HasMaxLength(64);
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.UserId);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
