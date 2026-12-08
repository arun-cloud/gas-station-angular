using GasStation.Domain.Entities;
using GasStation.Domain.Enums;
using GasStation.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GasStation.Infrastructure.Persistence;

/// <summary>Idempotent first-run seed: company, settings, system reference data and the first admin.</summary>
public sealed class DbSeeder(
    AppDbContext db,
    UserManager<ApplicationUser> users,
    IOptions<SeedOptions> options,
    ILogger<DbSeeder> logger)
{
    private readonly SeedOptions _opt = options.Value;

    /// <summary>System reference lists the app relies on. Codes must not change.</summary>
    public static readonly IReadOnlyList<(string Code, string Name, string NameAr, (string Code, string Name, string NameAr)[] Values)> SystemCategories =
    [
        ("PAYMENT_METHOD", "Payment methods", "طرق الدفع",
            [("CASH", "Cash", "نقدي"), ("MADA", "Mada", "مدى"), ("CREDIT_CARD", "Credit card", "بطاقة ائتمان"), ("BANK_TRANSFER", "Bank transfer", "تحويل بنكي")]),
        ("EXPENSE_CATEGORY", "Expense categories", "فئات المصروفات",
            [("UTILITIES", "Utilities", "خدمات"), ("MAINTENANCE", "Maintenance", "صيانة"), ("SALARIES", "Salaries", "رواتب"), ("OTHER", "Other", "أخرى")]),
        ("UNIT", "Units of measure", "وحدات القياس",
            [("LITRE", "Litre", "لتر"), ("PIECE", "Piece", "قطعة")]),
    ];

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var company = await db.Companies.OrderBy(c => c.CreatedAt).FirstOrDefaultAsync(ct);
        if (company is null)
        {
            company = new Company { Name = _opt.CompanyName, VatNumber = _opt.CompanyVatNumber };
            db.Companies.Add(company);
            db.CompanySettings.Add(new CompanySettings { CompanyId = company.Id });
            if (_opt.CreateSampleBranch)
                db.Branches.Add(new Branch { CompanyId = company.Id, Code = "MAIN", Name = "Main Branch", NameAr = "الفرع الرئيسي" });
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Seeded company and default settings");
        }

        foreach (var (code, name, nameAr, values) in SystemCategories)
        {
            var category = await db.ReferenceDataCategories.Include(c => c.Values).FirstOrDefaultAsync(c => c.Code == code, ct);
            if (category is null)
            {
                category = new ReferenceDataCategory { Code = code, Name = name, NameAr = nameAr, IsSystem = true };
                db.ReferenceDataCategories.Add(category);
            }
            var order = 0;
            foreach (var (vCode, vName, vNameAr) in values)
            {
                order += 10;
                if (category.Values.All(v => v.Code != vCode))
                    category.Values.Add(new ReferenceDataValue { Code = vCode, Name = vName, NameAr = vNameAr, SortOrder = order });
            }
        }
        await db.SaveChangesAsync(ct);

        if (!await db.FuelProducts.AnyAsync(ct))
        {
            db.FuelProducts.AddRange(
                new FuelProduct { Code = "GASOLINE_91", Name = "Gasoline 91", NameAr = "بنزين 91", ColorHex = "#2E7D32", SortOrder = 10 },
                new FuelProduct { Code = "GASOLINE_95", Name = "Gasoline 95", NameAr = "بنزين 95", ColorHex = "#C62828", SortOrder = 20 },
                new FuelProduct { Code = "DIESEL", Name = "Diesel", NameAr = "ديزل", ColorHex = "#F9A825", SortOrder = 30 });
            await db.SaveChangesAsync(ct);
        }

        if (string.IsNullOrWhiteSpace(_opt.AdminEmail) || string.IsNullOrWhiteSpace(_opt.AdminPassword))
        {
            if (!await db.Users.AnyAsync(u => u.Role == UserRole.Admin, ct))
                logger.LogWarning("No admin exists. Set Seed__AdminEmail and Seed__AdminPassword to create one.");
            return;
        }

        var email = _opt.AdminEmail.Trim().ToLowerInvariant();
        if (await users.FindByEmailAsync(email) is null)
        {
            var admin = new ApplicationUser
            {
                UserName = email, Email = email, FullName = _opt.AdminFullName,
                Role = UserRole.Admin, Status = UserStatus.Active, EmailConfirmed = true,
            };
            var result = await users.CreateAsync(admin, _opt.AdminPassword);
            if (!result.Succeeded)
                throw new InvalidOperationException("Could not create seed admin: " + string.Join(" ", result.Errors.Select(e => e.Description)));
            logger.LogInformation("Seeded admin account {Email}", email);
        }
    }
}
