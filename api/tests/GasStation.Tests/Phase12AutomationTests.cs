using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using GasStation.Application.Automation;
using GasStation.Application.Branches;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Pricing;
using GasStation.Application.Purchasing;
using GasStation.Application.Shifts;
using GasStation.Application.Stock;
using GasStation.Domain.Entities;
using GasStation.Infrastructure.Persistence;
using GasStation.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GasStation.Tests;

/// <summary>Fuel order advice, the daily performance PDF and the morning email.</summary>
public sealed class Phase12AutomationTests : ApiTestBase
{
    private sealed class FakeEmail : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];
        public bool Fail { get; set; }
        public bool IsConfigured { get; set; } = true;
        public string? AppUrl => "https://station.example.com";
        public Task SendAsync(EmailMessage message, CancellationToken ct = default)
        {
            if (Fail) throw new EmailFailedException("The mail server refused the user name or password.");
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private readonly FakeEmail _email = new();
    private HttpClient _admin = null!;
    private Guid _branch;
    private Guid _bank;
    private readonly Dictionary<string, (Guid Fuel, Guid Tank, Guid Nozzle)> _f = [];

    public override async Task InitializeAsync()
    {
        Factory.OverrideServices = s => { s.RemoveAll<IEmailSender>(); s.AddSingleton<IEmailSender>(_email); };
        await base.InitializeAsync();
        _admin = await Factory.CreateAdminClientAsync();
        _branch = (await _admin.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options))!.Items.Single(b => b.Code == "MAIN").Id;
        (await _admin.PutAsJsonAsync($"/api/branches/{_branch}", new SaveBranchRequest("MAIN", "Main <b>& Co", "الرئيسي", null, null, null, SalesEntry: SalesEntryMode.ShiftTotals), Json.Options)).EnsureSuccessStatusCode();
        var fuels = (await _admin.GetFromJsonAsync<List<FuelProductDto>>("/api/fuel-products", Json.Options))!;
        var pump = await Read<DispenserDto>(await _admin.PostAsJsonAsync("/api/dispensers", new SaveDispenserRequest(_branch, 1, null, null), Json.Options));
        var n = 0;
        foreach (var (code, price, capacity, level) in new[] { ("GASOLINE_91", 2.18m, 30000m, 14000m), ("GASOLINE_95", 2.33m, 20000m, 1370m) })
        {
            n++;
            var fuel = fuels.Single(f => f.Code == code).Id;
            var tank = await Read<TankDto>(await _admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(_branch, n, fuel, capacity, 500, level), Json.Options));
            var d = await Read<DispenserDto>(await _admin.PostAsJsonAsync($"/api/dispensers/{pump.Id}/nozzles", new SaveNozzleRequest(n, tank.Id, 0), Json.Options));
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

    private SaveBranchAutomationRequest Settings(bool on = true, string sendAt = "00:00", params string[] to) =>
        new(_branch, on, sendAt, to.Length > 0 ? to : ["owner@example.com", "partner@example.com"], "en", 600000m, 2m, 4m, 20000m, 1000m,
            [new TankStartRequest(_f["91"].Tank, 6052m), new TankStartRequest(_f["95"].Tank, 2921m)]);

    private async Task<BranchAutomationDto> SaveAsync(SaveBranchAutomationRequest r) => await Read<BranchAutomationDto>(await _admin.PutAsJsonAsync("/api/automation", r, Json.Options));
    private async Task<FuelOrderPlanDto> PlanAsync(HttpClient? c = null) => (await (c ?? _admin).GetFromJsonAsync<FuelOrderPlanDto>($"/api/stock/orders?branchId={_branch}", Json.Options))!;

    private async Task<ShiftDto> ShiftAsync(decimal m91, decimal m95, decimal card, decimal cash)
    {
        var s = await Read<ShiftDto>(await _admin.PostAsJsonAsync("/api/shifts", new OpenShiftRequest(_branch, 0m, null, null), Json.Options));
        return await Read<ShiftDto>(await _admin.PostAsJsonAsync($"/api/shifts/{s.Id}/close", new CloseShiftRequest(cash, "note",
            [new ClosingReadingRequest(_f["91"].Nozzle, m91, 0), new ClosingReadingRequest(_f["95"].Nozzle, m95, 0)], card), Json.Options));
    }

    private async Task<T> DbAsync<T>(Func<AppDbContext, Task<T>> work)
    {
        using var scope = Factory.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
    /// <summary>Moves everything sold so far to yesterday, the day the morning report covers.</summary>
    private Task SoldYesterdayAsync() => DbAsync(async db =>
    {
        await db.Shifts.ExecuteUpdateAsync(s => s.SetProperty(x => x.BusinessDay, x => x.BusinessDay.AddDays(-1)));
        return await db.MeterSales.ExecuteUpdateAsync(s => s.SetProperty(x => x.BusinessDay, x => x.BusinessDay.AddDays(-1)));
    });
    private async Task<int> SendDueAsync()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMorningReportService>().SendDueAsync();
    }

    private static readonly FuelOrderRules Rules = new(2, 4, 20000, 1000);

    [Theory]
    // Sanabel on 22 December 2026: 95 is due now, 91 tomorrow.
    [InlineData(1370, 20000, 500, 2921, 0, FuelOrderAction.OrderToday, 11000, 0)]
    [InlineData(14000, 30000, 500, 6052, 0, FuelOrderAction.OrderLater, 17000, 1)]
    // An order on its way is counted, whole or in part.
    [InlineData(1370, 20000, 500, 2921, 11000, FuelOrderAction.OnTheWay, 0, 0)]
    [InlineData(1370, 20000, 500, 2921, 3000, FuelOrderAction.OrderToday, 8000, 0)]
    // Never more than one load, or than the tank can take.
    [InlineData(1000, 60000, 500, 9000, 0, FuelOrderAction.OrderToday, 20000, 0)]
    [InlineData(1370, 8000, 500, 2921, 0, FuelOrderAction.OrderToday, 6000, 0)]
    // Below zero on the book counts as empty.
    [InlineData(-530, 20000, 500, 2921, 0, FuelOrderAction.OrderToday, 12000, 0)]
    // A slow fuel at its low level still gets an order.
    [InlineData(900, 20000, 1000, 100, 0, FuelOrderAction.OrderToday, 1000, 0)]
    // Exactly two days left is not under two days yet.
    [InlineData(2000, 20000, 0, 1000, 0, FuelOrderAction.OrderLater, 3000, 1)]
    [InlineData(5000, 20000, 500, 0, 0, FuelOrderAction.NoPace, 0, 0)]
    public void Order_advice(int level, int capacity, int min, int perDay, int onOrder, FuelOrderAction action, int litres, int inDays)
    {
        var a = FuelOrderMath.Suggest(level, capacity, min, perDay, onOrder, Rules);
        Assert.Equal((action, (decimal)litres, inDays), (a.Action, a.Litres, a.InDays));
    }

    [Fact]
    public async Task Plan_uses_starting_sales_then_real_sales_and_open_orders()
    {
        Assert.All((await PlanAsync()).Fuels, f => Assert.Equal(FuelOrderAction.NoPace, f.Action));
        await SaveAsync(Settings());
        var plan = await PlanAsync();
        Assert.Equal("GASOLINE_95", plan.Fuels[0].FuelCode); // what to order comes first
        Assert.Equal((FuelOrderAction.OrderToday, 11000m, plan.Today), (plan.Fuels[0].Action, plan.Fuels[0].Litres, plan.Fuels[0].OrderOn));
        Assert.Equal((FuelOrderAction.OrderLater, 17000m, plan.Today.AddDays(1)), (plan.Fuels[1].Action, plan.Fuels[1].Litres, plan.Fuels[1].OrderOn));
        Assert.True(plan.Fuels[0].RoughPace);

        // One day of real sales counts for one of seven days: (6,052 x 6 + 1,000) / 7.
        await ShiftAsync(1000, 100, 0, 2413m);
        plan = await PlanAsync();
        Assert.Equal(5330.3m, plan.Fuels.Single(f => f.FuelCode == "GASOLINE_91").PerDay);
        Assert.NotNull(plan.StockAsOf);

        var supplier = await Read<SupplierDto>(await _admin.PostAsJsonAsync("/api/suppliers", new SaveSupplierRequest("NOOR", "Noor", null, null, null, null, null, null, 30, true), Json.Options));
        await Read<PurchaseOrderDto>(await _admin.PostAsJsonAsync("/api/purchase-orders",
            new CreatePurchaseOrderRequest(_branch, supplier.Id, null, null, [new PurchaseOrderLineRequest(_f["95"].Fuel, 11000, 1.9m)]), Json.Options));
        var g95 = (await PlanAsync()).Fuels.Single(f => f.FuelCode == "GASOLINE_95");
        Assert.Equal((FuelOrderAction.OnTheWay, 11000m), (g95.Action, g95.OnOrder));
    }

    [Fact]
    public async Task Cashiers_see_orders_but_not_settings_or_the_summary()
    {
        (await _admin.PostAsJsonAsync("/api/users", new GasStation.Application.Users.CreateUserRequest(
            "C", "t12@test.local", "Cashier123", null, GasStation.Domain.Enums.UserRole.Cashier, [_branch]), Json.Options)).EnsureSuccessStatusCode();
        var other = await Read<BranchDto>(await _admin.PostAsJsonAsync("/api/branches", new SaveBranchRequest("TWO", "Two", null, null, null, null), Json.Options));
        (await _admin.PostAsJsonAsync("/api/users", new GasStation.Application.Users.CreateUserRequest(
            "M", "m12@test.local", "Manager123", null, GasStation.Domain.Enums.UserRole.Manager, [other.Id]), Json.Options)).EnsureSuccessStatusCode();
        var cashier = await Factory.CreateClientAsAsync("t12@test.local", "Cashier123");
        Assert.Equal(2, (await PlanAsync(cashier)).Fuels.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/automation?branchId={_branch}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/reports/daily-summary.pdf?branchId={_branch}&day=2026-12-01")).StatusCode);
        // A manager of another branch sees nothing here, and no manager changes who gets the figures.
        var manager = await Factory.CreateClientAsAsync("m12@test.local", "Manager123");
        foreach (var url in new[] { $"/api/automation?branchId={_branch}", $"/api/stock/orders?branchId={_branch}", $"/api/reports/daily-summary.pdf?branchId={_branch}&day=2026-12-01" })
            Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync("/api/automation", Settings(), Json.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsync($"/api/automation/test-email?branchId={_branch}", null)).StatusCode);
    }

    [Fact]
    public async Task Settings_are_checked_and_kept()
    {
        foreach (var bad in new[]
                 {
                     Settings(to: "not-an-address"), Settings(to: "a@example.com\r\nBcc: x@example.com"), Settings(sendAt: "7am"),
                     Settings() with { Recipients = [] }, Settings() with { CoverDays = 2 }, Settings() with { MaxLoadLitres = 500 }, Settings() with { MonthTarget = -1 },
                 })
            Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PutAsJsonAsync("/api/automation", bad, Json.Options)).StatusCode);
        await SaveAsync(Settings(sendAt: "06:45"));
        var s = (await _admin.GetFromJsonAsync<BranchAutomationDto>($"/api/automation?branchId={_branch}", Json.Options))!;
        Assert.Equal(("06:45", 2, 600000m, true), (s.SendAt, s.Recipients.Count, s.MonthTarget, s.EmailReady));
        Assert.Equal([6052m, 2921m], s.Tanks.Select(t => t.StartingDailyLitres));
    }

    [Fact]
    public async Task Morning_report_goes_out_once_with_the_pdf()
    {
        await ShiftAsync(4963, 1000, 10000m, 3149.34m);
        await SoldYesterdayAsync();
        await SaveAsync(Settings());
        Assert.Equal(0, await SendDueAsync()); // turned on after today's time: starts tomorrow
        await DbAsync(db => db.BranchAutomations.ExecuteUpdateAsync(s => s.SetProperty(x => x.LastReportDay, (DateOnly?)null)));

        Assert.Equal(1, await SendDueAsync());
        Assert.Equal(0, await SendDueAsync());
        var mail = Assert.Single(_email.Sent);
        Assert.Equal(["owner@example.com", "partner@example.com"], mail.To);
        Assert.Contains("order", mail.Subject);
        Assert.Contains("13,149.34", mail.Html);
        Assert.Contains("Fuel to order today", mail.Html);
        Assert.Contains("https://station.example.com/reports", mail.Html);
        Assert.Contains("Main &lt;b&gt;&amp; Co", mail.Html); // names can't add markup
        Assert.DoesNotContain("<b>& Co", mail.Html);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(Assert.Single(mail.Attachments).Content, 0, 4));
        var saved = (await _admin.GetFromJsonAsync<BranchAutomationDto>($"/api/automation?branchId={_branch}", Json.Options))!;
        Assert.NotNull(saved.LastSentAt);
        Assert.Null(saved.LastError);
    }

    [Fact]
    public async Task A_failed_email_is_shown_and_tried_again_later()
    {
        await SaveAsync(Settings());
        await DbAsync(db => db.BranchAutomations.ExecuteUpdateAsync(s => s.SetProperty(x => x.LastReportDay, (DateOnly?)null)));
        _email.Fail = true;
        Assert.Equal(0, await SendDueAsync());
        Assert.Contains("user name or password", (await _admin.GetFromJsonAsync<BranchAutomationDto>($"/api/automation?branchId={_branch}", Json.Options))!.LastError);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsync($"/api/automation/test-email?branchId={_branch}", null)).StatusCode);
        _email.Fail = false;
        Assert.Equal(0, await SendDueAsync()); // waits first
        await DbAsync(db => db.BranchAutomations.ExecuteUpdateAsync(s => s.SetProperty(x => x.LastAttemptAt, DateTime.UtcNow.AddMinutes(-16))));
        Assert.Equal(1, await SendDueAsync());

        _email.Sent.Clear();
        Assert.Equal(HttpStatusCode.NoContent, (await _admin.PostAsync($"/api/automation/test-email?branchId={_branch}", null)).StatusCode);
        Assert.StartsWith("Test: ", Assert.Single(_email.Sent).Subject);
        _email.IsConfigured = false;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsync($"/api/automation/test-email?branchId={_branch}", null)).StatusCode);
    }

    [Fact]
    public async Task Summary_adds_up_and_prints_in_both_languages()
    {
        await SaveAsync(Settings());
        await Read<FuelDeliveryDto>(await _admin.PostAsJsonAsync("/api/stock/deliveries", new ReceiveDeliveryRequest(_f["91"].Tank, null, "DN-1", 1000, 1000, null, null, 1.5m, null), Json.Options));
        var closed = await ShiftAsync(1000, 0, 2000m, 170m); // 2,180.00 sold, 10.00 short
        var day = closed.BusinessDay;
        using (var scope = Factory.Services.CreateScope())
        {
            var s = await scope.ServiceProvider.GetRequiredService<IDailySummaryService>().BuildAsync(_branch, day);
            Assert.Equal((2180m, 2000m, 180m, 1000m), (s.Figures.Takings, s.Figures.Card, s.Figures.Cash, s.Figures.Litres));
            Assert.Equal(395.65m, s.Figures.FuelProfit); // 2,180 / 1.15 - 1,000 x 1.5
            Assert.Equal(-10m, Assert.Single(s.Shifts).Difference);
            Assert.Equal((1, 1000m), (Assert.Single(s.Pumps).Number, s.Pumps[0].Litres));
            Assert.Equal((170m, 3000m), (s.Safe, s.Bank));
            Assert.Null(s.Average);
            Assert.NotNull(s.Plan);
        }
        foreach (var lang in new[] { "en", "ar" })
        {
            var res = await _admin.GetAsync($"/api/reports/daily-summary.pdf?branchId={_branch}&day={day:yyyy-MM-dd}&language={lang}");
            Assert.Equal("application/pdf", res.Content.Headers.ContentType!.MediaType);
            Assert.True((await res.Content.ReadAsByteArrayAsync()).Length > 5000);
        }
        // An old day without sales still prints; a day that has not come does not.
        Assert.Equal(HttpStatusCode.OK, (await _admin.GetAsync($"/api/reports/daily-summary.pdf?branchId={_branch}&day={day.AddDays(-40):yyyy-MM-dd}")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.GetAsync($"/api/reports/daily-summary.pdf?branchId={_branch}&day={day.AddDays(3):yyyy-MM-dd}")).StatusCode);
    }

    [Fact]
    public async Task Smtp_sender_delivers_to_every_address_and_reports_refusals()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var port = ((IPEndPoint)server.LocalEndpoint).Port;
        var sender = new SmtpEmailSender(Options.Create(new EmailOptions { Host = "127.0.0.1", Port = port, From = "app@example.com", RequireTls = false, AppUrl = "javascript:alert(1)" }));
        Assert.True(sender.IsConfigured);
        Assert.Null(sender.AppUrl);
        var message = new EmailMessage(["a@example.com", "b@example.com"], "تجربة", "<p>x</p>", "x", [new EmailAttachment("r.pdf", "application/pdf", [1, 2, 3])]);

        foreach (var refuse in new[] { false, true })
        {
            var log = new StringBuilder();
            var talk = Task.Run(async () =>
            {
                using var c = await server.AcceptTcpClientAsync();
                using var r = new StreamReader(c.GetStream(), Encoding.UTF8);
                await using var w = new StreamWriter(c.GetStream(), new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
                await w.WriteLineAsync("220 test");
                var data = false;
                while (await r.ReadLineAsync() is { } line)
                {
                    log.AppendLine(line);
                    if (data) { if (line == ".") { data = false; await w.WriteLineAsync("250 ok"); } continue; }
                    if (line == "DATA") { data = true; await w.WriteLineAsync("354 go"); }
                    else if (line == "QUIT") { await w.WriteLineAsync("221 bye"); return; }
                    else await w.WriteLineAsync(refuse && line.StartsWith("RCPT") ? "550 no" : "250 ok");
                }
            });
            if (refuse) Assert.Contains("550", (await Assert.ThrowsAsync<EmailFailedException>(() => sender.SendAsync(message))).Message);
            else await sender.SendAsync(message);
            await talk.WaitAsync(TimeSpan.FromSeconds(10));
            if (refuse) continue;
            Assert.Contains("RCPT TO:<a@example.com>", log.ToString());
            Assert.Contains("RCPT TO:<b@example.com>", log.ToString());
            Assert.Contains("r.pdf", log.ToString());
        }
    }
}
