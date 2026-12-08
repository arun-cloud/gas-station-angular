using System.Net;
using System.Net.Http.Json;
using GasStation.Application.Branches;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Pricing;
using GasStation.Application.Reconciliation;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Application.Stock;
using GasStation.Application.Users;
using GasStation.Domain.Entities;
using GasStation.Domain.Enums;

namespace GasStation.Tests;

public sealed class Phase5Tests : ApiTestBase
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
        _tank = (await Read<TankDto>(await _admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(_branch, 1, g91.Id, 40000, 5000, 20000), Json.Options))).Id;
        var d = await Read<DispenserDto>(await _admin.PostAsJsonAsync("/api/dispensers", new SaveDispenserRequest(_branch, 1, null, null), Json.Options));
        _nozzle = (await Read<DispenserDto>(await _admin.PostAsJsonAsync($"/api/dispensers/{d.Id}/nozzles", new SaveNozzleRequest(1, _tank, 0m), Json.Options))).Nozzles.Single().Id;
        (await _admin.PostAsJsonAsync("/api/fuel-prices", new SetFuelPriceRequest([_branch], g91.Id, 2.18m, null, null), Json.Options)).EnsureSuccessStatusCode();
    }

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"{res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json.Options))!;
    }

    private async Task<decimal> BookAsync() =>
        (await _admin.GetFromJsonAsync<List<TankDto>>($"/api/tanks?branchId={_branch}", Json.Options))!.Single(t => t.Id == _tank).CurrentLevel;

    private ReceiveDeliveryRequest Delivery(string note, decimal litres) => new(_tank, null, note, litres, litres - 20, "1234 ABC", "Salem", 1.95m, null);

    [Fact]
    public async Task Delivery_raises_book_stock_and_is_unique_and_manager_only()
    {
        var d = await Read<FuelDeliveryDto>(await _admin.PostAsJsonAsync("/api/stock/deliveries", Delivery("DN-1", 5000), Json.Options));
        Assert.Equal(20m, d.ShortLitres);
        Assert.Equal(24980m, await BookAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PostAsJsonAsync("/api/stock/deliveries", Delivery("DN-1", 1000), Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync("/api/stock/deliveries", Delivery("DN-2", 30000), Json.Options)).StatusCode);

        (await _admin.PostAsJsonAsync("/api/users", new CreateUserRequest("C", "c5@test.local", "Cashier123", null, UserRole.Cashier, [_branch]), Json.Options)).EnsureSuccessStatusCode();
        var cashier = await Factory.CreateClientAsAsync("c5@test.local", "Cashier123");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync("/api/stock/deliveries", Delivery("DN-3", 1000), Json.Options)).StatusCode);
        // Cashiers may dip, but not reset book stock.
        (await cashier.PostAsJsonAsync("/api/stock/dips", new RecordDipRequest(_tank, null, 24900, 1520, 0, false, null), Json.Options)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync("/api/stock/dips", new RecordDipRequest(_tank, null, 24900, null, 0, true, null), Json.Options)).StatusCode);
    }

    [Fact]
    public async Task Dip_compares_with_book_and_can_reset_it()
    {
        var dip = await Read<TankDipDto>(await _admin.PostAsJsonAsync("/api/stock/dips", new RecordDipRequest(_tank, null, 19950, null, 12, false, "Morning dip"), Json.Options));
        Assert.Equal(20000m, dip.BookLitres);
        Assert.Equal(-50m, dip.Variance);
        Assert.Equal(20000m, await BookAsync());
        await Read<TankDipDto>(await _admin.PostAsJsonAsync("/api/stock/dips", new RecordDipRequest(_tank, null, 19950, null, 0, true, "Reset to dip"), Json.Options));
        Assert.Equal(19950m, await BookAsync());
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await _admin.PostAsJsonAsync("/api/stock/dips", new RecordDipRequest(_tank, null, 50000, null, 0, false, null), Json.Options)).StatusCode);
    }

    [Fact]
    public async Task Wet_stock_reconciles_dip_to_dip()
    {
        var shift = await Read<ShiftDto>(await _admin.PostAsJsonAsync("/api/shifts", new OpenShiftRequest(_branch, 0, null, null), Json.Options));
        await Read<TankDipDto>(await _admin.PostAsJsonAsync("/api/stock/dips", new RecordDipRequest(_tank, null, 20000, null, 0, false, null), Json.Options));
        await Read<FuelDeliveryDto>(await _admin.PostAsJsonAsync("/api/stock/deliveries", new ReceiveDeliveryRequest(_tank, null, "DN-9", 5000, 5000, null, null, null, null), Json.Options));
        await Read<SaleDto>(await _admin.PostAsJsonAsync("/api/sales", new CreateSaleRequest(_branch, Guid.NewGuid(),
            [new SaleLineRequest(_nozzle, 1000m, null)], [new SalePaymentRequest("CASH", 2180m, null)], null, null), Json.Options));
        await Read<TankDipDto>(await _admin.PostAsJsonAsync("/api/stock/dips", new RecordDipRequest(_tank, null, 23997, null, 0, false, null), Json.Options));
        await Read<TankDipDto>(await _admin.PostAsJsonAsync("/api/stock/dips", new RecordDipRequest(_tank, null, 23900, null, 0, false, null), Json.Options));

        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var periods = await _admin.GetFromJsonAsync<List<WetStockPeriodDto>>(
            $"/api/reconciliation/wet-stock?branchId={_branch}&from={day.AddDays(-1):yyyy-MM-dd}&to={day.AddDays(1):yyyy-MM-dd}", Json.Options);
        Assert.Equal(2, periods!.Count);
        var first = periods[0];
        Assert.Equal(5000m, first.DeliveredLitres);
        Assert.Equal(1000m, first.SoldLitres);
        Assert.Equal(24000m, first.ExpectedLitres);
        Assert.Equal(-3m, first.VarianceLitres);
        Assert.Equal(StockFlag.Ok, first.Flag);
        Assert.Null(periods[1].VariancePercent); // no sales between the last two dips
        _ = shift;
    }

    [Fact]
    public async Task Closed_day_locks_sales_voids_and_shifts()
    {
        var shift = await Read<ShiftDto>(await _admin.PostAsJsonAsync("/api/shifts", new OpenShiftRequest(_branch, 0, null, null), Json.Options));
        var sale = await Read<SaleDto>(await _admin.PostAsJsonAsync("/api/sales", new CreateSaleRequest(_branch, Guid.NewGuid(),
            [new SaleLineRequest(_nozzle, 10m, null)], [new SalePaymentRequest("CASH", 21.80m, null)], null, null), Json.Options));

        var day = await Read<DayReconciliationDto>(await _admin.GetAsync($"/api/reconciliation/day?branchId={_branch}"));
        Assert.Contains("OpenShift", day.Blockers);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await _admin.PostAsJsonAsync("/api/reconciliation/day/close", new CloseDayRequest(_branch, day.BusinessDay, null), Json.Options)).StatusCode);

        await Read<ShiftDto>(await _admin.PostAsJsonAsync($"/api/shifts/{shift.Id}/close",
            new CloseShiftRequest(21.80m, null, [new ClosingReadingRequest(_nozzle, 10m, 0)]), Json.Options));
        var closed = await Read<DayReconciliationDto>(await _admin.PostAsJsonAsync("/api/reconciliation/day/close", new CloseDayRequest(_branch, day.BusinessDay, "All good"), Json.Options));
        Assert.True(closed.IsClosed);
        Assert.Equal(10m, closed.MeterLitres);
        Assert.Equal(0m, closed.UnbilledLitres);
        Assert.Equal(21.80m, closed.Sales.Totals.Total);

        Assert.Equal(HttpStatusCode.Conflict,
            (await _admin.PostAsJsonAsync("/api/reconciliation/day/close", new CloseDayRequest(_branch, day.BusinessDay, null), Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync($"/api/sales/{sale.Id}/void", new VoidSaleRequest("late"), Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync("/api/shifts", new OpenShiftRequest(_branch, 0, null, null), Json.Options)).StatusCode);
        var list = await _admin.GetFromJsonAsync<PagedResult<DayCloseListItemDto>>($"/api/reconciliation/closed-days?branchId={_branch}", Json.Options);
        Assert.Equal(1, list!.TotalCount);
    }
}
