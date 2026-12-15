using System.Net.Http.Json;
using System.Security.Cryptography;
using GasStation.Application.Branches;
using GasStation.Application.Common;
using GasStation.Application.Companies;
using GasStation.Application.Equipment;
using GasStation.Application.Pricing;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Application.Zatca.Phase2;
using GasStation.Domain.Entities;
using GasStation.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GasStation.Tests;

/// <summary>Runs only when ZATCA_SANDBOX=1, because it calls ZATCA's public developer-portal sandbox over the internet.</summary>
public sealed class SandboxFactAttribute : FactAttribute
{
    public SandboxFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("ZATCA_SANDBOX") != "1")
            Skip = "Set ZATCA_SANDBOX=1 to run against ZATCA's developer-portal sandbox.";
    }
}

/// <summary>
/// The whole phase 2 flow against the real Fatoora sandbox (gw-fatoora.zatca.gov.sa/e-invoicing/developer-portal):
/// onboarding with the sandbox OTP, a simplified sale reported, a tax invoice cleared and a void reported as a credit note.
/// </summary>
public sealed class ZatcaSandboxTests : ApiTestBase
{
    public ZatcaSandboxTests()
    {
        Factory.Settings["Zatca:Phase2Enabled"] = "true";
        Factory.Settings["Zatca:Environment"] = "Sandbox";
        Factory.Settings["Zatca:KeyEncryptionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        Factory.Settings["Zatca:SubmitEnabled"] = "false";
    }

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"{res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json.Options))!;
    }

    [SandboxFact]
    public async Task Onboard_report_clear_and_credit_against_the_sandbox()
    {
        var admin = await Factory.CreateAdminClientAsync();
        var branch = (await admin.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options))!.Items.Single(b => b.Code == "MAIN").Id;
        (await admin.PutAsJsonAsync("/api/company", new UpdateCompanyRequest("Test Fuel Co", "شركة وقود الاختبار", "399999999900003", "1010010000",
            "King Fahd Road", "Riyadh", null, null), Json.Options)).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/branches/{branch}", new SaveBranchRequest("MAIN", "Main branch", "الفرع الرئيسي", "King Fahd Road", "Riyadh",
            null, "1234", "Al Olaya", "12345"), Json.Options)).EnsureSuccessStatusCode();
        var g91 = (await admin.GetFromJsonAsync<List<FuelProductDto>>("/api/fuel-products", Json.Options))!.Single(f => f.Code == "GASOLINE_91").Id;
        var tank = (await Read<TankDto>(await admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(branch, 1, g91, 40000, 5000, 20000), Json.Options))).Id;
        var d = await Read<DispenserDto>(await admin.PostAsJsonAsync("/api/dispensers", new SaveDispenserRequest(branch, 1, null, null), Json.Options));
        var nozzle = (await Read<DispenserDto>(await admin.PostAsJsonAsync($"/api/dispensers/{d.Id}/nozzles", new SaveNozzleRequest(1, tank, 0m), Json.Options))).Nozzles.Single().Id;
        (await admin.PostAsJsonAsync("/api/fuel-prices", new SetFuelPriceRequest([branch], g91, 2.33m, null, null), Json.Options)).EnsureSuccessStatusCode();
        await Read<ShiftDto>(await admin.PostAsJsonAsync("/api/shifts", new OpenShiftRequest(branch, 0, null, null), Json.Options));

        var unit = await Read<ZatcaDeviceDto>(await admin.PostAsJsonAsync("/api/zatca/units", new StartOnboardingRequest(branch), Json.Options));
        // 123345 is the OTP ZATCA publishes for its developer-portal sandbox.
        unit = await Read<ZatcaDeviceDto>(await admin.PostAsJsonAsync($"/api/zatca/units/{unit.Id}/onboard", new OtpRequest("123345"), Json.Options));
        Assert.Equal(ZatcaDeviceStatus.Active, unit.Status);

        var simplified = await Read<SaleDto>(await admin.PostAsJsonAsync("/api/sales", new CreateSaleRequest(branch, Guid.NewGuid(),
            [new SaleLineRequest(nozzle, 20.512m, null)], [new SalePaymentRequest("CASH", Math.Round(20.512m * 2.33m, 2), null)], null, null), Json.Options));
        var standard = await Read<SaleDto>(await admin.PostAsJsonAsync("/api/sales", new CreateSaleRequest(branch, Guid.NewGuid(),
            [new SaleLineRequest(nozzle, 40m, null)], [new SalePaymentRequest("MADA", 93.20m, null)], "Fleet Co", "300000000000003",
            new BuyerAddressRequest("Olaya St", "4321", "Al Malaz", "Riyadh", "11564")), Json.Options));
        await Read<SaleDto>(await admin.PostAsJsonAsync($"/api/sales/{simplified.Id}/void", new VoidSaleRequest("Wrong nozzle"), Json.Options));

        using var scope = Factory.Services.CreateScope();
        Assert.Equal(3, await scope.ServiceProvider.GetRequiredService<IZatcaDocumentService>().SubmitDueAsync(50));
        var docs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ZatcaDocuments.AsNoTracking().OrderBy(x => x.Icv).ToListAsync();
        Assert.All(docs, x => Assert.True(x.Status is ZatcaDocumentStatus.Reported or ZatcaDocumentStatus.Cleared or ZatcaDocumentStatus.AcceptedWithWarnings,
            $"{x.Number}: {x.Status} {x.Messages}"));
        Assert.Equal(ZatcaDocumentStatus.Cleared, docs.Single(x => x.SaleInvoiceId == standard.Id).Status);
        Assert.NotNull(docs.Single(x => x.SaleInvoiceId == standard.Id).QrCode);
    }
}
