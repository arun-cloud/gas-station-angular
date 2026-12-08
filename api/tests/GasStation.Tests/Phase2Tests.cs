using System.Net;
using System.Net.Http.Json;
using GasStation.Application.Branches;
using GasStation.Application.Calibration;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Pricing;
using GasStation.Domain.Entities;

namespace GasStation.Tests;

public sealed class Phase2Tests : ApiTestBase
{
    private HttpClient _admin = null!;
    private Guid _branch;
    private FuelProductDto _g91 = null!;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _admin = await Factory.CreateAdminClientAsync();
        _branch = (await _admin.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options))!.Items.Single(b => b.Code == "MAIN").Id;
        _g91 = (await _admin.GetFromJsonAsync<List<FuelProductDto>>("/api/fuel-products", Json.Options))!.Single(f => f.Code == "GASOLINE_91");
    }

    private async Task<TankDto> CreateTankAsync(int number = 1, decimal capacity = 40000, decimal min = 5000, decimal opening = 20000)
    {
        var res = await _admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(_branch, number, _g91.Id, capacity, min, opening), Json.Options);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<TankDto>(Json.Options))!;
    }

    [Fact]
    public async Task Tank_reports_fill_and_low_level()
    {
        var tank = await CreateTankAsync(opening: 4000);
        Assert.Equal(10m, tank.FillPercent);
        Assert.True(tank.IsLow);
    }

    [Fact]
    public async Task Tank_rejects_opening_level_above_capacity()
    {
        var res = await _admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(_branch, 2, _g91.Id, 1000, 100, 2000), Json.Options);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Dispenser_with_nozzles_draws_fuel_from_its_tank()
    {
        var tank = await CreateTankAsync();
        var d = await (await _admin.PostAsJsonAsync("/api/dispensers", new SaveDispenserRequest(_branch, 1, "Tokheim", "SN1"), Json.Options))
            .Content.ReadFromJsonAsync<DispenserDto>(Json.Options);
        var withNozzle = await (await _admin.PostAsJsonAsync($"/api/dispensers/{d!.Id}/nozzles", new SaveNozzleRequest(1, tank.Id, 1250.5m), Json.Options))
            .Content.ReadFromJsonAsync<DispenserDto>(Json.Options);
        var nozzle = Assert.Single(withNozzle!.Nozzles);
        Assert.Equal("GASOLINE_91", nozzle.FuelProduct.Code);
        Assert.Equal(1250.5m, nozzle.TotalizerReading);

        var dup = await _admin.PostAsJsonAsync($"/api/dispensers/{d.Id}/nozzles", new SaveNozzleRequest(1, tank.Id, 0), Json.Options);
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);

        var blocked = await _admin.PutAsJsonAsync($"/api/tanks/{tank.Id}/active", new { isActive = false }, Json.Options);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blocked.StatusCode);
    }

    [Fact]
    public async Task Price_board_shows_current_and_scheduled_prices()
    {
        (await _admin.PostAsJsonAsync("/api/fuel-prices", new SetFuelPriceRequest([_branch], _g91.Id, 2.18m, null, "Initial"), Json.Options))
            .EnsureSuccessStatusCode();
        var future = DateTime.UtcNow.AddDays(3);
        var scheduled = await (await _admin.PostAsJsonAsync("/api/fuel-prices", new SetFuelPriceRequest([_branch], _g91.Id, 2.33m, future, null), Json.Options))
            .Content.ReadFromJsonAsync<List<FuelPriceDto>>(Json.Options);

        var board = await _admin.GetFromJsonAsync<List<CurrentPriceDto>>($"/api/fuel-prices/board?branchId={_branch}", Json.Options);
        var row = board!.Single(r => r.FuelProduct.Code == "GASOLINE_91");
        Assert.Equal(2.18m, row.Current!.PricePerLitre);
        Assert.Equal(2.33m, row.Next!.PricePerLitre);
        Assert.True(row.Next.IsScheduled);

        (await _admin.DeleteAsync($"/api/fuel-prices/{scheduled!.Single().Id}")).EnsureSuccessStatusCode();
        var current = row.Current.Id;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.DeleteAsync($"/api/fuel-prices/{current}")).StatusCode);
    }

    [Fact]
    public async Task Price_cannot_start_in_the_past()
    {
        var res = await _admin.PostAsJsonAsync("/api/fuel-prices",
            new SetFuelPriceRequest([_branch], _g91.Id, 2.10m, DateTime.UtcNow.AddDays(-1), null), Json.Options);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
    }

    [Fact]
    public async Task Calibration_outside_tolerance_fails_and_shows_as_overdue()
    {
        var tank = await CreateTankAsync();
        var d = await (await _admin.PostAsJsonAsync("/api/dispensers", new SaveDispenserRequest(_branch, 1, null, null), Json.Options))
            .Content.ReadFromJsonAsync<DispenserDto>(Json.Options);
        d = await (await _admin.PostAsJsonAsync($"/api/dispensers/{d!.Id}/nozzles", new SaveNozzleRequest(1, tank.Id, 0), Json.Options))
            .Content.ReadFromJsonAsync<DispenserDto>(Json.Options);
        var nozzleId = d!.Nozzles[0].Id;

        var due = await _admin.GetFromJsonAsync<List<CalibrationDueDto>>($"/api/calibrations/due?branchId={_branch}", Json.Options);
        Assert.Equal(CalibrationDueState.Never, due!.Single().State);

        // Meter shows 20.20 L but the can holds 20.00 L: +1% error, above the 0.5% default tolerance.
        var rec = await (await _admin.PostAsJsonAsync("/api/calibrations",
            new RecordCalibrationRequest(nozzleId, DateTime.UtcNow, 20.20m, 20.00m, "SASO tech", "C-1", null, null), Json.Options))
            .Content.ReadFromJsonAsync<CalibrationDto>(Json.Options);
        Assert.Equal(CalibrationResult.Fail, rec!.Result);
        Assert.Equal(1.000m, rec.VariancePercent);

        due = await _admin.GetFromJsonAsync<List<CalibrationDueDto>>($"/api/calibrations/due?branchId={_branch}", Json.Options);
        Assert.Equal(CalibrationDueState.Overdue, due!.Single().State);

        var pass = await (await _admin.PostAsJsonAsync("/api/calibrations",
            new RecordCalibrationRequest(nozzleId, DateTime.UtcNow, 20.04m, 20.00m, null, null, null, null), Json.Options))
            .Content.ReadFromJsonAsync<CalibrationDto>(Json.Options);
        Assert.Equal(CalibrationResult.Pass, pass!.Result);
        Assert.NotNull(pass.NextDueOn);
    }
}
