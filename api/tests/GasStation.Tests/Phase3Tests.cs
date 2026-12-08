using System.Net;
using System.Net.Http.Json;
using GasStation.Application.Branches;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Pricing;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Application.Users;
using GasStation.Domain.Entities;
using GasStation.Domain.Enums;

namespace GasStation.Tests;

public sealed class Phase3Tests : ApiTestBase
{
    private HttpClient _admin = null!;
    private Guid _branch;
    private Guid _tank;
    private Guid _nozzle;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _admin = await Factory.CreateAdminClientAsync();
        _branch = (await _admin.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options))!.Items.Single(b => b.Code == "MAIN").Id;
        var g91 = (await _admin.GetFromJsonAsync<List<FuelProductDto>>("/api/fuel-products", Json.Options))!.Single(f => f.Code == "GASOLINE_91");
        var tank = await Read<TankDto>(await _admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(_branch, 1, g91.Id, 40000, 5000, 20000), Json.Options));
        _tank = tank.Id;
        var d = await Read<DispenserDto>(await _admin.PostAsJsonAsync("/api/dispensers", new SaveDispenserRequest(_branch, 1, null, null), Json.Options));
        var withNozzle = await Read<DispenserDto>(await _admin.PostAsJsonAsync($"/api/dispensers/{d.Id}/nozzles", new SaveNozzleRequest(1, _tank, 0), Json.Options));
        _nozzle = withNozzle.Nozzles.Single().Id;
        (await _admin.PostAsJsonAsync("/api/fuel-prices", new SetFuelPriceRequest([_branch], g91.Id, 2.18m, null, null), Json.Options)).EnsureSuccessStatusCode();
        (await _admin.PostAsJsonAsync("/api/shifts", new OpenShiftRequest(_branch, 0, null, null), Json.Options)).EnsureSuccessStatusCode();
    }

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"{res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json.Options))!;
    }

    private async Task<decimal> TankLevelAsync() =>
        (await _admin.GetFromJsonAsync<List<TankDto>>($"/api/tanks?branchId={_branch}", Json.Options))!.Single(t => t.Id == _tank).CurrentLevel;

    private CreateSaleRequest Litres(decimal litres, decimal pay, string method = "CASH", Guid? reference = null) =>
        new(_branch, reference ?? Guid.NewGuid(), [new SaleLineRequest(_nozzle, litres, null)], [new SalePaymentRequest(method, pay, null)], null, null);

    [Fact]
    public void Vat_split_for_inclusive_price()
    {
        var (net, vat, total) = Vat.Split(10m, 2.18m, 15m, true);
        Assert.Equal(21.80m, total);
        Assert.Equal(18.96m, net);
        Assert.Equal(2.84m, vat);
        Assert.Equal(22.936m, Vat.LitresForAmount(50m, 2.18m, 15m, true));
    }

    [Fact]
    public void Business_day_respects_cutoff()
    {
        // 03:30 Riyadh on 9 Dec = 00:30 UTC; with a 04:00 cut-off it belongs to 8 Dec.
        var utc = new DateTime(2026, 12, 9, 0, 30, 0, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(2026, 12, 8), BusinessDay.Of(utc, "Asia/Riyadh", new TimeOnly(4, 0)));
        Assert.Equal(new DateOnly(2026, 12, 9), BusinessDay.Of(utc, "Asia/Riyadh", new TimeOnly(0, 0)));
    }

    [Fact]
    public void Zatca_qr_encodes_tlv()
    {
        var bytes = Convert.FromBase64String(ZatcaQr.Build("Seller", "300000000000003", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), 115m, 15m));
        Assert.Equal(1, bytes[0]);
        Assert.Equal(6, bytes[1]);
        Assert.Equal("Seller", System.Text.Encoding.UTF8.GetString(bytes, 2, 6));
    }

    [Fact]
    public async Task Sale_by_litres_prices_vat_numbers_and_reduces_tank()
    {
        var sale = await Read<SaleDto>(await _admin.PostAsJsonAsync("/api/sales", Litres(10m, 21.80m), Json.Options));
        Assert.Equal(21.80m, sale.GrandTotal);
        Assert.Equal(2.84m, sale.VatTotal);
        Assert.Equal(InvoiceKind.Simplified, sale.Kind);
        Assert.Matches(@"^MAIN-\d{4}-000001$", sale.Number);
        Assert.False(string.IsNullOrEmpty(sale.QrCode));
        Assert.Equal("GASOLINE_91", sale.Lines.Single().FuelCode);

        var second = await Read<SaleDto>(await _admin.PostAsJsonAsync("/api/sales", Litres(1m, 2.18m), Json.Options));
        Assert.EndsWith("000002", second.Number);

        Assert.Equal(19989m, await TankLevelAsync());
    }

    [Fact]
    public async Task Sale_by_amount_charges_exact_amount()
    {
        var req = new CreateSaleRequest(_branch, Guid.NewGuid(), [new SaleLineRequest(_nozzle, null, 50m)],
            [new SalePaymentRequest("MADA", 30m, "1234"), new SalePaymentRequest("CASH", 20m, null)], null, null);
        var sale = await Read<SaleDto>(await _admin.PostAsJsonAsync("/api/sales", req, Json.Options));
        Assert.Equal(50m, sale.GrandTotal);
        Assert.Equal(22.936m, sale.Lines.Single().Quantity);
        Assert.Equal(2, sale.Payments.Count);
    }

    [Fact]
    public async Task Retried_sale_returns_same_invoice()
    {
        var reference = Guid.NewGuid();
        var a = await Read<SaleDto>(await _admin.PostAsJsonAsync("/api/sales", Litres(5m, 10.90m, reference: reference), Json.Options));
        var b = await Read<SaleDto>(await _admin.PostAsJsonAsync("/api/sales", Litres(5m, 10.90m, reference: reference), Json.Options));
        Assert.Equal(a.Id, b.Id);
        var list = await _admin.GetFromJsonAsync<PagedResult<SaleListItemDto>>($"/api/sales?branchId={_branch}", Json.Options);
        Assert.Equal(1, list!.TotalCount);
    }

    [Fact]
    public async Task Sale_rejects_wrong_payment_total_and_unknown_method()
    {
        var wrong = await _admin.PostAsJsonAsync("/api/sales", Litres(10m, 20m), Json.Options);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrong.StatusCode);
        var unknown = await _admin.PostAsJsonAsync("/api/sales", Litres(10m, 21.80m, "BITCOIN"), Json.Options);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknown.StatusCode);
        var both = new CreateSaleRequest(_branch, Guid.NewGuid(), [new SaleLineRequest(_nozzle, 1m, 2m)], [new SalePaymentRequest("CASH", 2m, null)], null, null);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync("/api/sales", both, Json.Options)).StatusCode);
    }

    [Fact]
    public async Task B2b_sale_is_standard_invoice()
    {
        var req = Litres(10m, 21.80m) with { CustomerName = "Acme Transport", CustomerVatNumber = "310000000000003" };
        var sale = await Read<SaleDto>(await _admin.PostAsJsonAsync("/api/sales", req, Json.Options));
        Assert.Equal(InvoiceKind.Standard, sale.Kind);
        var bad = Litres(1m, 2.18m) with { CustomerName = "X", CustomerVatNumber = "123" };
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync("/api/sales", bad, Json.Options)).StatusCode);
    }

    [Fact]
    public async Task Void_restores_stock_excludes_from_summary_and_needs_manager()
    {
        var sale = await Read<SaleDto>(await _admin.PostAsJsonAsync("/api/sales", Litres(10m, 21.80m), Json.Options));
        await Read<SaleDto>(await _admin.PostAsJsonAsync("/api/sales", Litres(1m, 2.18m, "MADA"), Json.Options));

        (await _admin.PostAsJsonAsync("/api/users",
            new CreateUserRequest("Till", "till@test.local", "Cashier123", null, UserRole.Cashier, [_branch]), Json.Options)).EnsureSuccessStatusCode();
        var cashier = await Factory.CreateClientAsAsync("till@test.local", "Cashier123");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync($"/api/sales/{sale.Id}/void", new VoidSaleRequest("x"), Json.Options)).StatusCode);

        var voided = await Read<SaleDto>(await _admin.PostAsJsonAsync($"/api/sales/{sale.Id}/void", new VoidSaleRequest("Wrong pump"), Json.Options));
        Assert.Equal(InvoiceStatus.Voided, voided.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PostAsJsonAsync($"/api/sales/{sale.Id}/void", new VoidSaleRequest("again"), Json.Options)).StatusCode);

        Assert.Equal(19999m, await TankLevelAsync());

        var summary = await _admin.GetFromJsonAsync<SalesSummaryDto>($"/api/sales/summary?branchId={_branch}", Json.Options);
        Assert.Equal(1, summary!.Totals.Count);
        Assert.Equal(2.18m, summary.Totals.Total);
        Assert.Equal(1, summary.Voided);
        Assert.Equal("MADA", Assert.Single(summary.ByPayment).Method);
    }

    [Fact]
    public async Task Sale_without_price_is_rejected()
    {
        var diesel = (await _admin.GetFromJsonAsync<List<FuelProductDto>>("/api/fuel-products", Json.Options))!.Single(f => f.Code == "DIESEL");
        var tank = await Read<TankDto>(await _admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(_branch, 2, diesel.Id, 40000, 5000, 20000), Json.Options));
        var d = await Read<DispenserDto>(await _admin.PostAsJsonAsync("/api/dispensers", new SaveDispenserRequest(_branch, 2, null, null), Json.Options));
        var n = (await Read<DispenserDto>(await _admin.PostAsJsonAsync($"/api/dispensers/{d.Id}/nozzles", new SaveNozzleRequest(1, tank.Id, 0), Json.Options))).Nozzles.Single();
        var req = new CreateSaleRequest(_branch, Guid.NewGuid(), [new SaleLineRequest(n.Id, 1m, null)], [new SalePaymentRequest("CASH", 1m, null)], null, null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync("/api/sales", req, Json.Options)).StatusCode);
    }
}
