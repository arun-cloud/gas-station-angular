using System.Net;
using System.Net.Http.Json;
using GasStation.Application.Branches;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Insights;
using GasStation.Application.Zatca;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using GasStation.Application.Pricing;
using GasStation.Application.Purchasing;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Application.Stock;
using GasStation.Application.Users;
using GasStation.Domain.Entities;
using GasStation.Domain.Enums;

namespace GasStation.Tests;

public sealed class Phase8Tests : ApiTestBase
{
    private HttpClient _admin = null!;
    private Guid _branch;
    private Guid _tank;
    private Guid _nozzle;
    private Guid _g91;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _admin = await Factory.CreateAdminClientAsync();
        _branch = (await _admin.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options))!.Items.Single(b => b.Code == "MAIN").Id;
        _g91 = (await _admin.GetFromJsonAsync<List<FuelProductDto>>("/api/fuel-products", Json.Options))!.Single(f => f.Code == "GASOLINE_91").Id;
        _tank = (await Read<TankDto>(await _admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(_branch, 1, _g91, 40000, 5000, 6000), Json.Options))).Id;
        var d = await Read<DispenserDto>(await _admin.PostAsJsonAsync("/api/dispensers", new SaveDispenserRequest(_branch, 1, null, null), Json.Options));
        _nozzle = (await Read<DispenserDto>(await _admin.PostAsJsonAsync($"/api/dispensers/{d.Id}/nozzles", new SaveNozzleRequest(1, _tank, 0m), Json.Options))).Nozzles.Single().Id;
        (await _admin.PostAsJsonAsync("/api/fuel-prices", new SetFuelPriceRequest([_branch], _g91, 2.18m, null, null), Json.Options)).EnsureSuccessStatusCode();
    }

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"{res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json.Options))!;
    }

    private async Task<SaleDto> SellAsync(decimal litres)
    {
        if ((await _admin.GetAsync($"/api/shifts/current?branchId={_branch}")).StatusCode == HttpStatusCode.NoContent)
            await Read<ShiftDto>(await _admin.PostAsJsonAsync("/api/shifts", new OpenShiftRequest(_branch, 0, null, null), Json.Options));
        return await Read<SaleDto>(await _admin.PostAsJsonAsync("/api/sales", new CreateSaleRequest(_branch, Guid.NewGuid(),
            [new SaleLineRequest(_nozzle, litres, null)], [new SalePaymentRequest("CASH", Math.Round(litres * 2.18m, 2), null)], null, null), Json.Options));
    }

    private async Task<HttpClient> CashierAsync()
    {
        (await _admin.PostAsJsonAsync("/api/users", new CreateUserRequest("C", "c8@test.local", "Cashier123", null, UserRole.Cashier, [_branch]), Json.Options)).EnsureSuccessStatusCode();
        return await Factory.CreateClientAsAsync("c8@test.local", "Cashier123");
    }

    private async Task<ZatcaComplianceDto> ComplianceAsync(HttpClient? client = null)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return await Read<ZatcaComplianceDto>(await (client ?? _admin).GetAsync(
            $"/api/zatca/compliance?branchId={_branch}&from={today.AddDays(-2):yyyy-MM-dd}&to={today.AddDays(2):yyyy-MM-dd}"));
    }

    private static ZatcaCheckDto Check(ZatcaComplianceDto d, string code) => d.InvoiceChecks.Concat(d.Seller).Single(c => c.Code == code);

    [Fact]
    public async Task Sales_are_hash_chained_and_tampering_is_reported()
    {
        var a = await SellAsync(10);
        var b = await SellAsync(12);
        var c = await SellAsync(8);

        var ok = await ComplianceAsync();
        Assert.Equal(3, ok.Invoices);
        Assert.Equal(3, ok.Chained);
        Assert.Equal(ZatcaCheckStatus.Pass, Check(ok, "chain").Status);
        Assert.Equal(ZatcaCheckStatus.Pass, Check(ok, "sequence").Status);
        Assert.Equal(ZatcaCheckStatus.Pass, Check(ok, "totals").Status);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GasStation.Infrastructure.Persistence.AppDbContext>();
            var rows = await db.SaleInvoices.Where(i => i.BranchId == _branch).OrderBy(i => i.Sequence).ToListAsync();
            Assert.Equal(InvoiceHashChain.Genesis, rows[0].PreviousHash);
            Assert.Equal(rows[0].InvoiceHash, rows[1].PreviousHash);
            Assert.Equal(rows[1].InvoiceHash, rows[2].PreviousHash);
            // Someone edits a stored total directly in the database.
            rows[1].GrandTotal += 1m;
            await db.SaveChangesAsync();
        }

        var tampered = await ComplianceAsync();
        var chain = Check(tampered, "chain");
        Assert.Equal(ZatcaCheckStatus.Fail, chain.Status);
        Assert.Equal(b.Number, Assert.Single(chain.Examples).InvoiceNumber);
        Assert.Equal("content", chain.Examples[0].Detail);
        Assert.Equal(ZatcaCheckStatus.Fail, Check(tampered, "totals").Status);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GasStation.Infrastructure.Persistence.AppDbContext>();
            var middle = await db.SaleInvoices.Include(i => i.Lines).Include(i => i.Payments).SingleAsync(i => i.Id == b.Id);
            db.RemoveRange(middle.Payments);
            db.RemoveRange(middle.Lines);
            db.Remove(middle);
            await db.SaveChangesAsync();
        }

        var deleted = await ComplianceAsync();
        var gap = Check(deleted, "sequence");
        Assert.Equal(ZatcaCheckStatus.Fail, gap.Status);
        Assert.EndsWith("-000002", Assert.Single(gap.Examples).Detail);
        // The invoice after the gap no longer links to the one before it.
        Assert.Equal(c.Number, Assert.Single(Check(deleted, "chain").Examples).InvoiceNumber);
        Assert.Equal("link", Check(deleted, "chain").Examples[0].Detail);
        Assert.DoesNotContain(Check(deleted, "chain").Examples, e => e.InvoiceNumber == a.Number);
    }

    [Fact]
    public async Task Monitor_checks_seller_details_raises_alerts_and_is_for_managers()
    {
        await SellAsync(5);
        var d = await ComplianceAsync();
        Assert.Equal(4, d.Seller.Count);
        Assert.False(d.Phase2Enabled);

        // A malformed company VAT number fails the seller check and raises an urgent-enough alert on the next scan.
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<GasStation.Infrastructure.Persistence.AppDbContext>();
            var company = await db.Companies.SingleAsync();
            company.VatNumber = "12345";
            await db.SaveChangesAsync();
        }
        Assert.Equal(ZatcaCheckStatus.Fail, Check(await ComplianceAsync(), "sellerVat").Status);
        (await _admin.PostAsync($"/api/notifications/scan?branchId={_branch}", null)).EnsureSuccessStatusCode();
        var alerts = await _admin.GetFromJsonAsync<PagedResult<NotificationDto>>($"/api/notifications?branchId={_branch}", Json.Options);
        var z = Assert.Single(alerts!.Items, n => n.Kind == NotificationKind.ZatcaIssue && n.Params["check"] == "sellerVat");
        Assert.Equal("/zatca", z.Link);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var tooLong = await _admin.GetAsync($"/api/zatca/compliance?branchId={_branch}&from={today.AddDays(-200):yyyy-MM-dd}&to={today:yyyy-MM-dd}");
        Assert.Equal((HttpStatusCode)422, tooLong.StatusCode);

        var cashier = await CashierAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/zatca/compliance?branchId={_branch}&from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}")).StatusCode);
        // Cashiers do not see e-invoicing alerts.
        var theirs = await cashier.GetFromJsonAsync<PagedResult<NotificationDto>>($"/api/notifications?branchId={_branch}", Json.Options);
        Assert.DoesNotContain(theirs!.Items, n => n.Kind == NotificationKind.ZatcaIssue);
    }

    [Fact]
    public async Task Api_sends_security_headers_and_health_endpoints_answer()
    {
        var anon = Factory.CreateClient();
        var live = await anon.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("nosniff", live.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", live.Headers.GetValues("X-Frame-Options").Single());
        Assert.False(live.Headers.Contains("Server"));
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync("/health/ready")).StatusCode);

        var api = await _admin.GetAsync($"/api/dashboard?branchId={_branch}");
        Assert.True(api.Headers.CacheControl!.NoStore);
    }

    [Theory]
    [InlineData("short", "Server=db;Database=x", "Jwt__Key")]
    [InlineData("replace-with-a-random-string-of-at-least-32-characters", "Server=db;Database=x", "example value")]
    [InlineData("a-proper-random-key-a-proper-random-key-1234", "", "ConnectionStrings__Default")]
    public void Production_refuses_unsafe_settings(string key, string conn, string expected)
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = key, ["ConnectionStrings:Default"] = conn,
        }).Build();
        var env = new FakeEnv { EnvironmentName = "Production" };
        var ex = Assert.Throws<InvalidOperationException>(void () => GasStation.Api.Infrastructure.StartupChecks.Validate(config, env));
        Assert.Contains(expected, ex.Message);
    }

    private sealed class FakeEnv : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "";
        public string ApplicationName { get; set; } = "GasStation";
        public string ContentRootPath { get; set; } = "";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
