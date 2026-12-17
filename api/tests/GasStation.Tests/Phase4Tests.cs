using System.Net;
using System.Net.Http.Json;
using GasStation.Application.Branches;
using GasStation.Application.Cash;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Maintenance;
using GasStation.Application.Pricing;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Application.Users;
using GasStation.Domain.Entities;
using GasStation.Domain.Enums;

namespace GasStation.Tests;

public sealed class Phase4Tests : ApiTestBase
{
    private HttpClient _admin = null!;
    private Guid _branch;
    private Guid _pump;
    private Guid _nozzle;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _admin = await Factory.CreateAdminClientAsync();
        _branch = (await _admin.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options))!.Items.Single(b => b.Code == "MAIN").Id;
        var g91 = (await _admin.GetFromJsonAsync<List<FuelProductDto>>("/api/fuel-products", Json.Options))!.Single(f => f.Code == "GASOLINE_91");
        var tank = await Read<TankDto>(await _admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(_branch, 1, g91.Id, 40000, 5000, 20000), Json.Options));
        var d = await Read<DispenserDto>(await _admin.PostAsJsonAsync("/api/dispensers", new SaveDispenserRequest(_branch, 1, null, null), Json.Options));
        _pump = d.Id;
        _nozzle = (await Read<DispenserDto>(await _admin.PostAsJsonAsync($"/api/dispensers/{d.Id}/nozzles", new SaveNozzleRequest(1, tank.Id, 1000m), Json.Options))).Nozzles.Single().Id;
        (await _admin.PostAsJsonAsync("/api/fuel-prices", new SetFuelPriceRequest([_branch], g91.Id, 2.18m, null, null), Json.Options)).EnsureSuccessStatusCode();
    }

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"{res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json.Options))!;
    }

    private Task<HttpResponseMessage> Sell(decimal litres, decimal pay, string method) =>
        _admin.PostAsJsonAsync("/api/sales", new CreateSaleRequest(_branch, Guid.NewGuid(),
            [new SaleLineRequest(_nozzle, litres, null)], [new SalePaymentRequest(method, pay, null)], null, null), Json.Options);

    private Task<ShiftDto> Open(decimal floatAmount = 200m) =>
        _admin.PostAsJsonAsync("/api/shifts", new OpenShiftRequest(_branch, floatAmount, null, null), Json.Options).ContinueWith(t => Read<ShiftDto>(t.Result)).Unwrap();

    [Fact]
    public async Task Open_snapshots_totalizers_and_allows_one_open_shift()
    {
        var shift = await Open();
        Assert.Equal(1, shift.Number);
        Assert.Equal(1000m, Assert.Single(shift.Readings).OpeningReading);
        var second = await _admin.PostAsJsonAsync("/api/shifts", new OpenShiftRequest(_branch, 0, null, null), Json.Options);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var current = await _admin.GetFromJsonAsync<ShiftDto>($"/api/shifts/current?branchId={_branch}", Json.Options);
        Assert.Equal(shift.Id, current!.Id);
    }

    [Fact]
    public async Task Sales_need_an_open_shift()
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Sell(1m, 2.18m, "CASH")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _admin.GetAsync($"/api/shifts/current?branchId={_branch}")).StatusCode);
    }

    [Fact]
    public async Task Close_reconciles_drawer_meters_and_safe()
    {
        var shift = await Open(200m);
        await Read<SaleDto>(await Sell(10m, 21.80m, "CASH"));
        await Read<SaleDto>(await Sell(5m, 10.90m, "MADA"));
        var afterDrop = await Read<ShiftDto>(await _admin.PostAsJsonAsync($"/api/shifts/{shift.Id}/drops", new CashDropRequest(100m, "BAG-1", null), Json.Options));
        Assert.Equal(121.80m, afterDrop.Cash.Expected);
        Assert.Equal(21.80m, afterDrop.Cash.CashSales);

        var tooBig = await _admin.PostAsJsonAsync($"/api/shifts/{shift.Id}/drops", new CashDropRequest(500m, null, null), Json.Options);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooBig.StatusCode);

        var closed = await Read<ShiftDto>(await _admin.PostAsJsonAsync($"/api/shifts/{shift.Id}/close",
            new CloseShiftRequest(121.80m, null, [new ClosingReadingRequest(_nozzle, 1015.5m, 0.5m)]), Json.Options));
        Assert.Equal(ShiftStatus.Closed, closed.Status);
        Assert.Equal(0m, closed.Cash.Variance);
        var reading = Assert.Single(closed.Readings);
        Assert.Equal(15m, reading.MeterLitres);
        Assert.Equal(15m, reading.InvoicedLitres);

        var pumps = await _admin.GetFromJsonAsync<List<DispenserDto>>($"/api/dispensers?branchId={_branch}", Json.Options);
        Assert.Equal(1015.5m, pumps!.Single().Nozzles.Single().TotalizerReading);

        var safe = await _admin.GetFromJsonAsync<SafeDto>($"/api/cash/safe?branchId={_branch}", Json.Options);
        Assert.Equal(21.80m, safe!.Balance); // -200 float + 100 drop + 121.80 handover
        Assert.Equal(3, safe.Movements.TotalCount);

        var next = await Open(0);
        Assert.Equal(2, next.Number);
        Assert.Equal(1015.5m, next.Readings.Single().OpeningReading);
    }

    [Fact]
    public async Task Close_validates_readings_and_requires_note_for_large_variance()
    {
        var shift = await Open(100m);
        var lower = await _admin.PostAsJsonAsync($"/api/shifts/{shift.Id}/close",
            new CloseShiftRequest(100m, null, [new ClosingReadingRequest(_nozzle, 999m, 0)]), Json.Options);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, lower.StatusCode);
        var missing = await _admin.PostAsJsonAsync($"/api/shifts/{shift.Id}/close", new CloseShiftRequest(100m, null, []), Json.Options);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.StatusCode);
        var shortNoNote = await _admin.PostAsJsonAsync($"/api/shifts/{shift.Id}/close",
            new CloseShiftRequest(80m, null, [new ClosingReadingRequest(_nozzle, 1000m, 0)]), Json.Options);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, shortNoNote.StatusCode);
        var withNote = await Read<ShiftDto>(await _admin.PostAsJsonAsync($"/api/shifts/{shift.Id}/close",
            new CloseShiftRequest(80m, "Change given twice", [new ClosingReadingRequest(_nozzle, 1000m, 0)]), Json.Options));
        Assert.Equal(-20m, withNote.Cash.Variance);
    }

    [Fact]
    public async Task Safe_deposits_cannot_exceed_balance_and_are_manager_only()
    {
        var bank = await CreateBankAccountAsync(_admin, _branch);
        var over = await _admin.PostAsJsonAsync("/api/cash/deposits", new BankDepositRequest(_branch, bank, 50m, "DS-1", null, null), Json.Options);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, over.StatusCode);
        await Read<CashMovementDto>(await _admin.PostAsJsonAsync("/api/cash/adjustments", new SafeAdjustmentRequest(_branch, 500m, "Opening balance"), Json.Options));
        var dep = await Read<CashMovementDto>(await _admin.PostAsJsonAsync("/api/cash/deposits", new BankDepositRequest(_branch, bank, 300m, "DS-1", null, null), Json.Options));
        Assert.Equal(-300m, dep.Amount);
        var safe = await _admin.GetFromJsonAsync<SafeDto>($"/api/cash/safe?branchId={_branch}", Json.Options);
        Assert.Equal(200m, safe!.Balance);
        Assert.Equal(300m, safe.DepositedThisMonth);

        (await _admin.PostAsJsonAsync("/api/users", new CreateUserRequest("T", "t4@test.local", "Cashier123", null, UserRole.Cashier, [_branch]), Json.Options)).EnsureSuccessStatusCode();
        var cashier = await Factory.CreateClientAsAsync("t4@test.local", "Cashier123");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/cash/safe?branchId={_branch}")).StatusCode);
    }

    [Fact]
    public async Task Fault_takes_pump_out_of_service_until_resolved()
    {
        await Open(0);
        var fault = await Read<MaintenanceLogDto>(await _admin.PostAsJsonAsync("/api/maintenance",
            new ReportFaultRequest(_branch, _pump, null, "Nozzle leaking", null, FaultSeverity.High, true), Json.Options));
        Assert.Equal(1, fault.DispenserNumber);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Sell(1m, 2.18m, "CASH")).StatusCode);

        var noRepair = await _admin.PutAsJsonAsync($"/api/maintenance/{fault.Id}", new UpdateFaultRequest(FaultStatus.Resolved, FaultSeverity.High, null, null, null), Json.Options);
        Assert.Equal(HttpStatusCode.BadRequest, noRepair.StatusCode);
        var resolved = await Read<MaintenanceLogDto>(await _admin.PutAsJsonAsync($"/api/maintenance/{fault.Id}",
            new UpdateFaultRequest(FaultStatus.Resolved, FaultSeverity.High, "Replaced hose seal", "Tokheim service", 350m), Json.Options));
        Assert.NotNull(resolved.ResolvedAt);
        await Read<SaleDto>(await Sell(1m, 2.18m, "CASH"));

        var open = await _admin.GetFromJsonAsync<PagedResult<MaintenanceLogDto>>($"/api/maintenance?branchId={_branch}&status=open", Json.Options);
        Assert.Equal(0, open!.TotalCount);
    }
}
