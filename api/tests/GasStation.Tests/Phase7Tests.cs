using System.Net;
using System.Net.Http.Json;
using GasStation.Application.Branches;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Insights;
using GasStation.Application.Pricing;
using GasStation.Application.Purchasing;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Application.Stock;
using GasStation.Application.Users;
using GasStation.Domain.Entities;
using GasStation.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GasStation.Tests;

public sealed class Phase7Tests : ApiTestBase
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
        // Complete seller details, so the e-invoicing checks (Phase 8) add no alerts of their own here.
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GasStation.Infrastructure.Persistence.AppDbContext>();
        (await db.Companies.SingleAsync()).NameAr = "شركة المحطات";
        await db.SaveChangesAsync();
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
        (await _admin.PostAsJsonAsync("/api/users", new CreateUserRequest("C", "c7@test.local", "Cashier123", null, UserRole.Cashier, [_branch]), Json.Options)).EnsureSuccessStatusCode();
        return await Factory.CreateClientAsAsync("c7@test.local", "Cashier123");
    }

    [Fact]
    public async Task Changes_and_sign_ins_are_audited_for_admins_only()
    {
        var b = await Read<BranchDto>(await _admin.PostAsJsonAsync("/api/branches", new SaveBranchRequest("AUD", "Audit branch", null, null, null, null), Json.Options));
        await Read<BranchDto>(await _admin.PutAsJsonAsync($"/api/branches/{b.Id}", new SaveBranchRequest("AUD", "Audit branch renamed", null, null, "Jeddah", null), Json.Options));
        (await Factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { email = ApiFactory.AdminEmail, password = "wrong-password" })).StatusCode.ToString();

        var log = await _admin.GetFromJsonAsync<PagedResult<AuditLogDto>>($"/api/audit-logs?entityType=Branch&search={b.Id}", Json.Options);
        Assert.Equal(["Updated", "Created"], log!.Items.Select(i => i.Action));
        var update = log.Items[0];
        Assert.Equal("Audit branch", update.Changes["Name"].Old);
        Assert.Equal("Audit branch renamed", update.Changes["Name"].New);
        Assert.NotEqual("System", update.UserName);

        var signIns = await _admin.GetFromJsonAsync<PagedResult<AuditLogDto>>("/api/audit-logs?entityType=ApplicationUser&pageSize=50", Json.Options);
        Assert.Contains(signIns!.Items, i => i.Action == "SignInFailed");
        Assert.Contains(signIns.Items, i => i.Action == "SignedIn");
        Assert.DoesNotContain(signIns.Items, i => i.Changes.ContainsKey("PasswordHash") && i.Changes["PasswordHash"].New != "•••");

        // A sale moves the tank's book level but that alone is not logged as a tank change.
        await SellAsync(10);
        var tankLog = await _admin.GetFromJsonAsync<PagedResult<AuditLogDto>>($"/api/audit-logs?entityType=Tank&search={_tank}", Json.Options);
        Assert.Equal(["Created"], tankLog!.Items.Select(i => i.Action));

        var cashier = await CashierAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/audit-logs")).StatusCode);
    }

    [Fact]
    public async Task Scan_raises_and_resolves_alerts_with_read_state_per_user()
    {
        await SellAsync(1500); // 6000 -> 4500, below the 5000 minimum
        var s = await Read<SupplierDto>(await _admin.PostAsJsonAsync("/api/suppliers", new SaveSupplierRequest("S7", "S7", null, null, null, null, null, null, 30, true), Json.Options));
        var today = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);
        await Read<SupplierInvoiceDto>(await _admin.PostAsJsonAsync("/api/supplier-invoices",
            new CreateSupplierInvoiceRequest(_branch, s.Id, null, "OLD-1", today.AddDays(-45), null, 100m, 15m, null), Json.Options));
        (await _admin.PostAsync($"/api/notifications/scan?branchId={_branch}", null)).EnsureSuccessStatusCode();

        var list = await _admin.GetFromJsonAsync<PagedResult<NotificationDto>>($"/api/notifications?branchId={_branch}", Json.Options);
        Assert.Contains(list!.Items, n => n.Kind == NotificationKind.LowTank && n.Params["litres"] == "4500");
        Assert.Contains(list.Items, n => n.Kind == NotificationKind.OverdueBill && n.Params["invoice"] == "OLD-1");
        Assert.Equal(2, (await _admin.GetFromJsonAsync<UnreadCountDto>($"/api/notifications/unread-count?branchId={_branch}", Json.Options))!.Count);

        // Cashiers see the tank alert but not money matters.
        var cashier = await CashierAsync();
        var theirs = await cashier.GetFromJsonAsync<PagedResult<NotificationDto>>($"/api/notifications?branchId={_branch}", Json.Options);
        Assert.Equal([NotificationKind.LowTank], theirs!.Items.Select(n => n.Kind));

        var low = list.Items.Single(n => n.Kind == NotificationKind.LowTank);
        (await _admin.PostAsync($"/api/notifications/{low.Id}/read", null)).EnsureSuccessStatusCode();
        Assert.Equal(1, (await _admin.GetFromJsonAsync<UnreadCountDto>($"/api/notifications/unread-count?branchId={_branch}", Json.Options))!.Count);
        Assert.Equal(1, (await cashier.GetFromJsonAsync<UnreadCountDto>($"/api/notifications/unread-count?branchId={_branch}", Json.Options))!.Count);

        // A delivery lifts the tank above its minimum: the next scan clears the alert.
        await Read<FuelDeliveryDto>(await _admin.PostAsJsonAsync("/api/stock/deliveries",
            new ReceiveDeliveryRequest(_tank, null, "DN-71", 10000, 10000, null, null, null, null), Json.Options));
        (await _admin.PostAsync($"/api/notifications/scan?branchId={_branch}", null)).EnsureSuccessStatusCode();
        var after = await _admin.GetFromJsonAsync<PagedResult<NotificationDto>>($"/api/notifications?branchId={_branch}&includeResolved=true", Json.Options);
        Assert.NotNull(after!.Items.Single(n => n.Kind == NotificationKind.LowTank).ResolvedAt);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsync($"/api/notifications/scan?branchId={_branch}", null)).StatusCode);
    }

    [Fact]
    public async Task Reports_add_up_sales_margin_and_vat()
    {
        await Read<FuelDeliveryDto>(await _admin.PostAsJsonAsync("/api/stock/deliveries",
            new ReceiveDeliveryRequest(_tank, null, "DN-72", 10000, 10000, null, null, 1.80m, null), Json.Options));
        var a = await SellAsync(100);
        var b = await SellAsync(50);
        var voided = await SellAsync(20);
        (await _admin.PostAsJsonAsync($"/api/sales/{voided.Id}/void", new VoidSaleRequest("Test"), Json.Options)).EnsureSuccessStatusCode();
        var day = a.BusinessDay;

        var sales = await _admin.GetFromJsonAsync<SalesReportDto>($"/api/reports/sales?branchId={_branch}&from={day.AddDays(-2):yyyy-MM-dd}&to={day:yyyy-MM-dd}", Json.Options);
        Assert.Equal(3, sales!.Days.Count);
        Assert.Equal(2, sales.Totals.Invoices);
        Assert.Equal(1, sales.Totals.Voided);
        Assert.Equal(150m, sales.Totals.Litres);
        Assert.Equal(a.GrandTotal + b.GrandTotal, sales.Totals.Total);
        Assert.Equal(sales.Totals.Total, sales.Days.Sum(d => d.Total));
        Assert.Equal(a.GrandTotal + b.GrandTotal, sales.ByPayment.Single(p => p.Method == "CASH").Amount);

        await Read<ExpenseDto>(await _admin.PostAsJsonAsync("/api/expenses",
            new CreateExpenseRequest(_branch, "UTILITIES", day, "Power", null, 115m, 15m, ExpensePaidFrom.Bank, null, await CreateBankAccountAsync(_admin, _branch)), Json.Options));
        var margin = await _admin.GetFromJsonAsync<MarginReportDto>($"/api/reports/margin?branchId={_branch}&from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}", Json.Options);
        var fuel = margin!.Fuels.Single();
        Assert.Equal(1.80m, fuel.UnitCost);
        Assert.Equal(270m, fuel.Cost);
        Assert.Equal(a.NetTotal + b.NetTotal - 270m, margin.GrossMargin);
        Assert.Equal(100m, margin.Expenses);
        Assert.Equal(margin.GrossMargin - 100m, margin.OperatingResult);

        var vat = await _admin.GetFromJsonAsync<VatReportDto>($"/api/reports/vat?branchId={_branch}&from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}", Json.Options);
        Assert.Equal(a.VatTotal + b.VatTotal, vat!.OutputVat);
        Assert.Equal(15m, vat.InputVat);
        Assert.Equal(vat.OutputVat - 15m, vat.NetVatDue);
        Assert.Equal(2, vat.SimplifiedInvoices);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.GetAsync($"/api/reports/sales?branchId={_branch}&from=2026-01-10&to=2026-01-01")).StatusCode);
    }

    [Fact]
    public async Task Dashboards_show_the_day_and_every_branch()
    {
        var sale = await SellAsync(40);
        var dash = await _admin.GetFromJsonAsync<BranchDashboardDto>($"/api/dashboard?branchId={_branch}", Json.Options);
        Assert.Equal(14, dash!.Last14Days.Count);
        Assert.Equal(sale.GrandTotal, dash.TodaySales.Total);
        Assert.Equal(5960m, dash.Tanks.Single().Level);
        Assert.NotNull(dash.OpenShift);
        Assert.NotNull(dash.SafeBalance);

        var cashier = await CashierAsync();
        var theirs = await cashier.GetFromJsonAsync<BranchDashboardDto>($"/api/dashboard?branchId={_branch}", Json.Options);
        Assert.Null(theirs!.SafeBalance);
        Assert.Null(theirs.Owed);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/dashboard/overview")).StatusCode);

        var overview = await _admin.GetFromJsonAsync<List<BranchOverviewDto>>("/api/dashboard/overview", Json.Options);
        var main = overview!.Single(o => o.BranchId == _branch);
        Assert.Equal(sale.GrandTotal, main.TodayTotal);
        Assert.True(main.ShiftOpen);
    }
}
