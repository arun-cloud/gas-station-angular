using System.Net.Http.Headers;
using System.Net.Http.Json;
using GasStation.Application.Auth;
using GasStation.Infrastructure.Persistence;
using GasStation.Infrastructure.Persistence.Interceptors;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GasStation.Tests;

/// <summary>
/// Runs the real API in memory against a private SQLite database, so tests need no SQL Server.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@test.local";
    public const string AdminPassword = "Admin12345";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    /// <summary>Extra settings for one test class; set before the first request.</summary>
    public Dictionary<string, string?> Settings { get; } = new();
    /// <summary>Service replacements for one test class (for example a fake ZATCA gateway); set before the first request.</summary>
    public Action<IServiceCollection>? OverrideServices { get; set; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", "");
        builder.UseSetting("Jwt:Key", "test-signing-key-that-is-long-enough-1234567890");
        builder.UseSetting("Jwt:Issuer", "test");
        builder.UseSetting("Jwt:Audience", "test");
        builder.UseSetting("Seed:AdminEmail", AdminEmail);
        builder.UseSetting("Notifications:ScanEnabled", "false");
        builder.UseSetting("Email:SendEnabled", "false");
        builder.UseSetting("Seed:AdminPassword", AdminPassword);
        builder.UseSetting("Database:MigrateOnStartup", "false");
        builder.UseSetting("Database:SeedOnStartup", "false");
        foreach (var (key, value) in Settings) builder.UseSetting(key, value);

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            _connection.Open();
            services.AddDbContext<AppDbContext>((sp, o) =>
                o.UseSqlite(_connection).AddInterceptors(sp.GetRequiredService<AuditableEntityInterceptor>(), sp.GetRequiredService<AuditTrailInterceptor>()));
            OverrideServices?.Invoke(services);
        });
    }

    public async Task InitializeDatabaseAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync();
    }

    public async Task<HttpClient> CreateClientAsAsync(string email, string password)
    {
        var client = CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), Json.Options);
        res.EnsureSuccessStatusCode();
        var auth = await res.Content.ReadFromJsonAsync<AuthResponse>(Json.Options);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    public Task<HttpClient> CreateAdminClientAsync() => CreateClientAsAsync(AdminEmail, AdminPassword);

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}

public static class Json
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}

/// <summary>Gives each test class a fresh API and database.</summary>
public abstract class ApiTestBase : IAsyncLifetime
{
    protected ApiFactory Factory { get; } = new();

    public virtual async Task InitializeAsync() => await Factory.InitializeDatabaseAsync();

    /// <summary>Opens a bank account for the branch (owner only) and returns its id.</summary>
    protected static async Task<Guid> CreateBankAccountAsync(HttpClient admin, Guid branchId, string name = "Rajhi current", decimal opening = 0m)
    {
        var res = await admin.PostAsJsonAsync("/api/bank-accounts",
            new GasStation.Application.Treasury.CreateBankAccountRequest(branchId, "Al Rajhi", name, "SA0380000000608010167519", opening, null), Json.Options);
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"{res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<GasStation.Application.Treasury.BankAccountDto>(Json.Options))!.Id;
    }
    public virtual Task DisposeAsync()
    {
        Factory.Dispose();
        return Task.CompletedTask;
    }
}
