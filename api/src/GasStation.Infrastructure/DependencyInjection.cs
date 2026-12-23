using GasStation.Application.Sales;
using GasStation.Application.Auth;
using GasStation.Application.Common;
using GasStation.Application.Users;
using GasStation.Infrastructure.Identity;
using GasStation.Infrastructure.Persistence;
using GasStation.Infrastructure.Persistence.Interceptors;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GasStation.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<AuditTrailInterceptor>();

        var connectionString = config.GetConnectionString("Default");
        // "SqlServer" (default, production) or "Sqlite" (quick local demo without SQL Server; schema via EnsureCreated).
        var provider = config.GetValue("Database:Provider", "SqlServer");
        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            if (string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase))
                options.UseSqlite(string.IsNullOrWhiteSpace(connectionString) ? "Data Source=gasstation-demo.db" : connectionString);
            else if (!string.IsNullOrWhiteSpace(connectionString))
                options.UseSqlServer(connectionString, sql => sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName));
            options.AddInterceptors(sp.GetRequiredService<AuditableEntityInterceptor>(), sp.GetRequiredService<AuditTrailInterceptor>());
        });
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddIdentityCore<ApplicationUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 8;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
                o.Lockout.AllowedForNewUsers = true;
            })
            .AddEntityFrameworkStores<AppDbContext>();

        services.AddOptions<JwtOptions>().Bind(config.GetSection(JwtOptions.Section)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<SeedOptions>().Bind(config.GetSection(SeedOptions.Section));

        services.AddScoped<TokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserAdminService, UserAdminService>();
        services.AddScoped<IBranchAccessService, BranchAccessService>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<GasStation.Application.Stock.ISupplierNames, SupplierNames>();
        services.AddScoped<DbSeeder>();

        // ZATCA phase 2: crypto and key protection are stateless; the Fatoora client is a typed HttpClient.
        services.AddSingleton<GasStation.Application.Zatca.Phase2.IZatcaCrypto, Zatca.ZatcaCrypto>();
        services.AddSingleton<GasStation.Application.Zatca.Phase2.ISecretProtector, Zatca.SecretProtector>();
        services.AddHttpClient<GasStation.Application.Zatca.Phase2.IZatcaGateway, Zatca.ZatcaGateway>((sp, http) =>
            http.Timeout = TimeSpan.FromSeconds(Math.Clamp(
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<GasStation.Application.Zatca.ZatcaOptions>>().Value.HttpTimeoutSeconds, 5, 120)));

        services.AddOptions<Reports.EmailOptions>().Bind(config.GetSection(Reports.EmailOptions.Section));
        services.AddSingleton<GasStation.Application.Automation.IEmailSender, Reports.SmtpEmailSender>();
        services.AddSingleton<GasStation.Application.Automation.ISummaryRenderer, Reports.SummaryRenderer>();
        return services;
    }
}
