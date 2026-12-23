using System.Net;
using System.Net.Http.Json;
using GasStation.Application.Branches;
using GasStation.Application.Cash;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Insights;
using GasStation.Application.Pricing;
using GasStation.Application.Purchasing;
using GasStation.Application.Reconciliation;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Application.Stock;
using GasStation.Application.Treasury;
using GasStation.Domain.Entities;

namespace GasStation.Tests;

/// <summary>Branches that enter shift totals: sales from the pump meters at close, and the daily report.</summary>
public sealed class Phase11ShiftTotalsTests : ApiTestBase
{
    private HttpClient _admin = null!;
    private Guid _branch;
    private Guid _bank;
    private readonly Dictionary<string, (Guid Fuel, Guid Tank, Guid Nozzle)> _f = [];

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _admin = await Factory.CreateAdminClientAsync();
        _branch = (await _admin.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options))!.Items.Single(b => b.Code == "MAIN").Id;
        await SetModeAsync(SalesEntryMode.ShiftTotals);
        var fuels = (await _admin.GetFromJsonAsync<List<FuelProductDto>>("/api/fuel-products", Json.Options))!;
        var pump = await Read<DispenserDto>(await _admin.PostAsJsonAsync("/api/dispensers", new SaveDispenserRequest(_branch, 1, null, null), Json.Options));
        var n = 0;
        foreach (var (code, price, level, meter) in new[] { ("GASOLINE_91", 2.18m, 20000m, 1000m), ("GASOLINE_95", 2.33m, 10000m, 500m) })
        {
            n++;
            var fuel = fuels.Single(f => f.Code == code).Id;
            var tank = await Read<TankDto>(await _admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(_branch, n, fuel, 24000, 1000, level), Json.Options));
            var d = await Read<DispenserDto>(await _admin.PostAsJsonAsync($"/api/dispensers/{pump.Id}/nozzles", new SaveNozzleRequest(n, tank.Id, meter), Json.Options));
            (await _admin.PostAsJsonAsync("/api/fuel-prices", new SetFuelPriceRequest([_branch], fuel, price, null, null), Json.Options)).EnsureSuccessStatusCode();
            _f[code[^2..]] = (fuel, tank.Id, d.Nozzles.Single(x => x.Number == n).Id);
        }
        _bank = await CreateBankAccountAsync(_admin, _branch, opening: 1000m);
    }

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"{res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json.Options))!;
    }

    private async Task SetModeAsync(SalesEntryMode mode) =>
        (await _admin.PutAsJsonAsync($"/api/branches/{_branch}", new SaveBranchRequest("MAIN", "Main", null, null, null, null, SalesEntry: mode), Json.Options)).EnsureSuccessStatusCode();

    private async Task<ShiftDto> OpenAsync() =>
        await Read<ShiftDto>(await _admin.PostAsJsonAsync("/api/shifts", new OpenShiftRequest(_branch, 0m, null, null), Json.Options));

    private Task<HttpResponseMessage> CloseAsync(Guid id, decimal m91, decimal m95, decimal? card, decimal cash, string? note = null) =>
        _admin.PostAsJsonAsync($"/api/shifts/{id}/close", new CloseShiftRequest(cash, note,
            [new ClosingReadingRequest(_f["91"].Nozzle, m91, 0), new ClosingReadingRequest(_f["95"].Nozzle, m95, 0)], card), Json.Options);

    private Task<HttpResponseMessage> SellAsync(decimal litres, decimal pay, string method) =>
        _admin.PostAsJsonAsync("/api/sales", new CreateSaleRequest(_branch, Guid.NewGuid(),
            [new SaleLineRequest(_f["91"].Nozzle, litres, null)], [new SalePaymentRequest(method, pay, null)], null, null), Json.Options);

    private async Task<decimal> LevelAsync(string fuel) =>
        (await _admin.GetFromJsonAsync<List<TankDto>>($"/api/tanks?branchId={_branch}", Json.Options))!.Single(t => t.Id == _f[fuel].Tank).CurrentLevel;

    private async Task<DailyReportDto> DailyAsync(DateOnly from, DateOnly to) =>
        (await _admin.GetFromJsonAsync<DailyReportDto>($"/api/reports/daily?branchId={_branch}&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}", Json.Options))!;

    private static Task<HttpResponseMessage> Dip(HttpClient c, Guid tank, DateTime? at, decimal litres) =>
        c.PostAsJsonAsync("/api/stock/dips", new RecordDipRequest(tank, at, litres, null, 0, true, null), Json.Options);

    [Fact]
    public async Task Close_books_sales_stock_card_and_cash_from_the_meters()
    {
        var shift = await OpenAsync();
        Assert.Equal(SalesEntryMode.ShiftTotals, shift.SalesEntry);
        Assert.Equal("Rajhi current", shift.CardBankAccount);
        Assert.Equal(2.18m, shift.Readings.Single(r => r.NozzleId == _f["91"].Nozzle).UnitPrice);

        // 1,000 L of 91 = 2,180.00 and 500 L of 95 = 1,165.00. Card 2,000, so 1,345.00 in cash; 13.00 short needs a note.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CloseAsync(shift.Id, 2000, 1000, null, 1345m)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CloseAsync(shift.Id, 2000, 1000, 3345.01m, 0m)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CloseAsync(shift.Id, 2000, 1000, 2000m, 1332m)).StatusCode);
        Assert.Equal(20000m, await LevelAsync("91")); // nothing booked by the refused closes

        var closed = await Read<ShiftDto>(await CloseAsync(shift.Id, 2000, 1000, 2000m, 1332m, "Counted twice"));
        Assert.Equal(1345m, closed.Cash.Expected);
        Assert.Equal(1345m, closed.Cash.CashSales);
        Assert.Equal(-13m, closed.Cash.Variance);
        Assert.Equal(2000m, closed.CardTotal);
        Assert.Equal((0, 1500m, 3345m), (closed.Sales.Count, closed.Sales.Litres, closed.Sales.Total));
        Assert.Equal(2000m, closed.ByPayment.Single(p => p.Method == "CARD").Amount);

        Assert.Equal(19000m, await LevelAsync("91"));
        Assert.Equal(9500m, await LevelAsync("95"));
        var book = await _admin.GetFromJsonAsync<BankBookDto>($"/api/bank-accounts/{_bank}/entries", Json.Options);
        Assert.Equal(3000m, book!.Account.Balance);
        var safe = await _admin.GetFromJsonAsync<SafeDto>($"/api/cash/safe?branchId={_branch}", Json.Options);
        Assert.Equal(1332m, safe!.Balance);

        // Every other report counts the same sales.
        var day = closed.BusinessDay;
        var range = $"branchId={_branch}&from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}";
        var sales = await _admin.GetFromJsonAsync<SalesReportDto>($"/api/reports/sales?{range}", Json.Options);
        Assert.Equal((1500m, 3345m), (sales!.Totals.Litres, sales.Totals.Total));
        Assert.Equal(1345m, sales.ByPayment.Single(p => p.Method == "CASH").Amount);
        var vat = await _admin.GetFromJsonAsync<VatReportDto>($"/api/reports/vat?{range}", Json.Options);
        Assert.Equal(3345m, vat!.SalesNet + vat.OutputVat);
        var recon = await _admin.GetFromJsonAsync<DayReconciliationDto>($"/api/reconciliation/day?branchId={_branch}&day={day:yyyy-MM-dd}", Json.Options);
        Assert.Equal((3345m, 0m), (recon!.Sales.Totals.Total, recon.UnbilledLitres));
        var overview = await _admin.GetFromJsonAsync<List<BranchOverviewDto>>("/api/dashboard/overview", Json.Options);
        Assert.Equal(3345m, overview!.Single(b => b.BranchId == _branch).TodayTotal);
    }

    [Fact]
    public async Task Till_invoices_in_the_shift_are_not_counted_twice()
    {
        var shift = await OpenAsync();
        await Read<SaleDto>(await SellAsync(100m, 218m, "MADA"));
        await Read<SaleDto>(await SellAsync(50m, 109m, "CASH"));
        // 1,000 L moved: 150 invoiced, 850 from the meters (1,853.00). The card total covers the till's 218.00 too.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await CloseAsync(shift.Id, 2000, 500, 200m, 0m, "x")).StatusCode);
        var closed = await Read<ShiftDto>(await CloseAsync(shift.Id, 2000, 500, 1218m, 962m));
        Assert.Equal((2, 1000m, 2180m), (closed.Sales.Count, closed.Sales.Litres, closed.Sales.Total));
        Assert.Equal(962m, closed.Cash.Expected); // 2,180 - 1,218
        Assert.Equal(19000m, await LevelAsync("91"));
    }

    [Fact]
    public async Task Branches_that_enter_every_sale_are_unchanged()
    {
        await SetModeAsync(SalesEntryMode.EverySale);
        var shift = await OpenAsync();
        var closed = await Read<ShiftDto>(await CloseAsync(shift.Id, 1100, 500, null, 0m));
        Assert.Null(closed.CardTotal);
        Assert.Equal(0m, closed.Sales.Total);
        Assert.Equal(20000m, await LevelAsync("91"));
        Assert.Equal(100m, closed.Readings.Single(r => r.NozzleId == _f["91"].Nozzle).MeterLitres);
    }

    [Fact]
    public async Task Drops_dips_and_deliveries_work_around_an_open_shift()
    {
        var shift = await OpenAsync();
        // Cash can go to the safe before the app knows the sales.
        await Read<ShiftDto>(await _admin.PostAsJsonAsync($"/api/shifts/{shift.Id}/drops", new CashDropRequest(1000m, null, null), Json.Options));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Dip(_admin, _f["91"].Tank, null, 18900)).StatusCode);
        // Book still says 20,000 of 24,000, but fuel was sold: a 6,000 L delivery is accepted.
        await Read<FuelDeliveryDto>(await _admin.PostAsJsonAsync("/api/stock/deliveries",
            new ReceiveDeliveryRequest(_f["91"].Tank, null, "DN-1", 6000, 6000, null, null, null, null), Json.Options));
        var closed = await Read<ShiftDto>(await CloseAsync(shift.Id, 6000, 500, 9000m, 900m));
        Assert.Equal(900m, closed.Cash.Expected); // 10,900 - 9,000 - 1,000 dropped
        Assert.Equal(21000m, await LevelAsync("91"));
        await Read<TankDipDto>(await Dip(_admin, _f["91"].Tank, null, 20900));
        Assert.Equal(20900m, await LevelAsync("91"));
    }

    [Fact]
    public async Task Daily_report_ties_stock_money_and_balances()
    {
        var shift = await OpenAsync();
        var closed = await Read<ShiftDto>(await CloseAsync(shift.Id, 2000, 1000, 2000m, 1345m));
        var day = closed.BusinessDay;
        await Read<FuelDeliveryDto>(await _admin.PostAsJsonAsync("/api/stock/deliveries",
            new ReceiveDeliveryRequest(_f["95"].Tank, null, "DN-2", 3000, 3000, null, null, null, null), Json.Options));
        await Read<TankDipDto>(await Dip(_admin, _f["91"].Tank, null, 18950));
        // An expense dated yesterday leaves the safe and the bank yesterday.
        await Read<ExpenseDto>(await _admin.PostAsJsonAsync("/api/expenses",
            new CreateExpenseRequest(_branch, "OTHER", day.AddDays(-1), "Water", null, 45m, 0m, ExpensePaidFrom.Safe, null), Json.Options));
        await Read<ExpenseDto>(await _admin.PostAsJsonAsync("/api/expenses",
            new CreateExpenseRequest(_branch, "OTHER", day, "Bulbs", null, 100m, 0m, ExpensePaidFrom.Safe, null), Json.Options));

        var r = await DailyAsync(day.AddDays(-1), day.AddDays(5));
        Assert.Equal(day, r.To); // future days are left out
        Assert.Equal(2, r.Days.Count);
        var (before, now) = (r.Days[0], r.Days[1]);
        Assert.Equal((45m, -45m, 0m), (before.Expenses, before.SafeClosing, before.Sales));
        Assert.Equal((3345m, 2000m, 1345m, 100m), (now.Sales, now.Card, now.Cash, now.Expenses));
        Assert.Equal((-45m, 1200m), (now.SafeOpening, now.SafeClosing));
        Assert.Equal(3000m, now.BankClosing);
        Assert.Equal(1000m, r.Days.Sum(d => d.Other)); // the bank's opening balance
        Assert.False(now.ShiftOpen);

        var g91 = now.Fuels.Single(f => f.FuelProductId == _f["91"].Fuel);
        Assert.Equal((20000m, 0m, 1000m, -50m, 18950m), (g91.Opening, g91.Received, g91.Sold, g91.Adjusted, g91.Closing));
        var g95 = now.Fuels.Single(f => f.FuelProductId == _f["95"].Fuel);
        Assert.Equal((10000m, 3000m, 500m, 0m, 12500m), (g95.Opening, g95.Received, g95.Sold, g95.Adjusted, g95.Closing));
        Assert.Equal(g91.Opening, before.Fuels.Single(f => f.FuelProductId == _f["91"].Fuel).Closing);
    }

    [Fact]
    public async Task Daily_report_is_for_managers()
    {
        (await _admin.PostAsJsonAsync("/api/users", new GasStation.Application.Users.CreateUserRequest(
            "C", "t11@test.local", "Cashier123", null, GasStation.Domain.Enums.UserRole.Cashier, [_branch]), Json.Options)).EnsureSuccessStatusCode();
        var cashier = await Factory.CreateClientAsAsync("t11@test.local", "Cashier123");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/reports/daily?branchId={_branch}&from=2026-12-01&to=2026-12-02")).StatusCode);
    }
}
