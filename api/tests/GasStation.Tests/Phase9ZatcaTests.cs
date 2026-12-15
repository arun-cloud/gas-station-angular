using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using GasStation.Application.Branches;
using GasStation.Application.Common;
using GasStation.Application.Companies;
using GasStation.Application.Equipment;
using GasStation.Application.Pricing;
using GasStation.Application.Sales;
using GasStation.Application.Shifts;
using GasStation.Application.Users;
using GasStation.Application.Zatca;
using GasStation.Application.Zatca.Phase2;
using GasStation.Domain.Entities;
using GasStation.Domain.Enums;
using GasStation.Infrastructure.Persistence;
using GasStation.Infrastructure.Zatca;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Org.BouncyCastle.Asn1;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.OpenSsl;
using Org.BouncyCastle.Pkcs;
using Org.BouncyCastle.Security;

namespace GasStation.Tests;

/// <summary>Signing, hashing, QR and key protection, without the API.</summary>
public sealed class ZatcaCryptoTests
{
    private static readonly ZatcaCrypto Crypto = new();

    private static ZatcaInvoiceModel Model(InvoiceKind kind, ZatcaDocumentType type = ZatcaDocumentType.Invoice) => new()
    {
        Type = type, Kind = kind, Number = "MAIN-2026-000001", Uuid = Guid.NewGuid(), IssuedLocal = new DateTime(2026, 12, 15, 21, 30, 5),
        Icv = 7, PreviousHash = InvoiceHashChain.Genesis,
        Seller = new ZatcaParty("محطة الاختبار", "399999999900003", new ZatcaAddress("King Fahd Rd", "1234", "Al Olaya", "Riyadh", "12345"), "1010010000"),
        Buyer = kind == InvoiceKind.Standard ? new ZatcaParty("Fleet & Co", "300000000000003", new ZatcaAddress("Olaya St", "4321", "Al Malaz", "Riyadh", "11564"), null) : null,
        Lines = [new ZatcaLine(1, "Gasoline 91", 20.512m, "LTR", 41.56m, 6.23m, 15m)],
        NetTotal = 41.56m, VatTotal = 6.23m, GrandTotal = 47.79m, PaymentMeansCodes = ["10"],
        BillingReference = type == ZatcaDocumentType.CreditNote ? "MAIN-2026-000001" : null,
        Reason = type == ZatcaDocumentType.CreditNote ? "Wrong nozzle" : null,
    };

    private static (byte[] Key, string Token, ECPublicKeyParameters Public) Unit()
    {
        var pair = TestCertificates.NewKey();
        var token = TestCertificates.Issue(pair.Public, new X509Name("CN=EGS-MAIN, O=Test, C=SA"));
        return (PrivateKeyInfoFactory.CreatePrivateKeyInfo(pair.Private).GetDerEncoded(), token, (ECPublicKeyParameters)pair.Public);
    }

    [Fact]
    public void Csr_carries_the_fields_zatca_requires()
    {
        var kc = Crypto.CreateKeyAndCsr(new ZatcaCsrSubject("EGS-MAIN", "1-GasStation|2-1.0|3-abc", "Test Co", "Main", "399999999900003",
            "1100", "1234 King Fahd Rd, Riyadh", "Fuel retail", "Simulation"));
        using var reader = new StringReader(kc.CsrPem);
        var csr = (Pkcs10CertificationRequest)new PemReader(reader).ReadObject();
        Assert.True(csr.Verify());
        var subject = csr.GetCertificationRequestInfo().Subject;
        Assert.Equal("399999999900003", subject.GetValueList(new DerObjectIdentifier("2.5.4.97")).Single());
        Assert.Equal("SA", subject.GetValueList(X509Name.C).Single());
        var ext = csr.GetRequestedExtensions();
        var template = ext.GetExtension(new DerObjectIdentifier("1.3.6.1.4.1.311.20.2"));
        Assert.Contains("PREZATCA-Code-Signing", Encoding.ASCII.GetString(template.Value.GetOctets()));
        var san = GeneralNames.GetInstance(ext.GetExtension(X509Extensions.SubjectAlternativeName).GetParsedValue());
        var dir = X509Name.GetInstance(san.GetNames().Single().Name);
        Assert.Equal("1-GasStation|2-1.0|3-abc", dir.GetValueList(new DerObjectIdentifier("2.5.4.4")).Single());
        Assert.Equal("1100", dir.GetValueList(new DerObjectIdentifier("2.5.4.12")).Single());
        Assert.Equal("399999999900003", dir.GetValueList(new DerObjectIdentifier("0.9.2342.19200300.100.1.1")).Single());
        Assert.Equal("secp256k1", ((ECPrivateKeyParameters)PrivateKeyFactory.CreateKey(kc.PrivateKeyPkcs8)).PublicKeyParamSet.Id == "1.3.132.0.10" ? "secp256k1" : "other");
    }

    [Theory]
    [InlineData(InvoiceKind.Simplified)]
    [InlineData(InvoiceKind.Standard)]
    public void Signed_document_hashes_and_signature_verify(InvoiceKind kind)
    {
        var (key, token, pub) = Unit();
        var signed = Crypto.Sign(Model(kind), key, token, new DateTime(2026, 12, 15, 18, 30, 6, DateTimeKind.Utc));
        var doc = XDocument.Parse(signed.Xml);
        XNamespace ds = ZatcaUbl.Ds;

        // The invoice hash is reproducible from the signed document itself (signature parts and QR removed).
        var recomputed = Convert.ToBase64String(SHA256.HashData(ZatcaCrypto.CanonicalForHash(doc)));
        Assert.Equal(signed.InvoiceHash, recomputed);
        var refs = doc.Descendants(ds + "Reference").ToList();
        Assert.Equal(signed.InvoiceHash, refs[0].Element(ds + "DigestValue")!.Value);

        // SignatureValue is ECDSA-SHA256 over the hash bytes with the unit's key.
        var verifier = SignerUtilities.GetSigner("SHA-256withECDSA");
        verifier.Init(false, pub);
        var hashBytes = Convert.FromBase64String(signed.InvoiceHash);
        verifier.BlockUpdate(hashBytes, 0, hashBytes.Length);
        Assert.True(verifier.VerifySignature(Convert.FromBase64String(doc.Descendants(ds + "SignatureValue").Single().Value)));

        // Signed-properties digest: the element as Fatoora serializes it (namespaces declared where used).
        var start = signed.Xml.IndexOf("<xades:SignedProperties", StringComparison.Ordinal);
        var end = signed.Xml.IndexOf("</xades:SignedProperties>", StringComparison.Ordinal) + "</xades:SignedProperties>".Length;
        var block = signed.Xml[start..end]
            .Replace("<xades:SignedProperties ", "<xades:SignedProperties xmlns:xades=\"http://uri.etsi.org/01903/v1.3.2#\" ")
            .Replace("<ds:DigestMethod ", "<ds:DigestMethod xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\" ")
            .Replace("<ds:DigestValue>", "<ds:DigestValue xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\">")
            .Replace("<ds:X509IssuerName>", "<ds:X509IssuerName xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\">")
            .Replace("<ds:X509SerialNumber>", "<ds:X509SerialNumber xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\">");
        var spDigest = Convert.ToBase64String(Encoding.UTF8.GetBytes(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(block)))));
        Assert.Equal(spDigest, refs[1].Element(ds + "DigestValue")!.Value);
        Assert.Contains("CN=TSTZEINVOICESCA1-CA, DC=extgazt, DC=gov, DC=local", signed.Xml);

        XNamespace cbc = ZatcaUbl.Cbc;
        Assert.Equal(kind == InvoiceKind.Simplified ? "0200000" : "0100000", doc.Descendants(cbc + "InvoiceTypeCode").Single().Attribute("name")!.Value);
        if (kind == InvoiceKind.Standard) Assert.Null(signed.QrCode);
    }

    [Fact]
    public void Simplified_qr_has_the_nine_phase_2_fields()
    {
        var (key, token, _) = Unit();
        var signed = Crypto.Sign(Model(InvoiceKind.Simplified), key, token, DateTime.UtcNow);
        var tlv = Convert.FromBase64String(signed.QrCode!);
        var fields = new Dictionary<int, byte[]>();
        for (var i = 0; i < tlv.Length;) { var tag = tlv[i]; var len = tlv[i + 1]; fields[tag] = tlv[(i + 2)..(i + 2 + len)]; i += 2 + len; }
        Assert.Equal(Enumerable.Range(1, 9), fields.Keys.Order());
        Assert.Equal("محطة الاختبار", Encoding.UTF8.GetString(fields[1]));
        Assert.Equal("2026-12-15T21:30:05", Encoding.UTF8.GetString(fields[3]));
        Assert.Equal("47.79", Encoding.UTF8.GetString(fields[4]));
        Assert.Equal(signed.InvoiceHash, Encoding.UTF8.GetString(fields[6]));
        Assert.Equal(signed.QrCode, Crypto.ReadQr(signed.Xml));
    }

    [Fact]
    public void Credit_note_refers_to_the_invoice_and_gives_the_reason()
    {
        var (key, token, _) = Unit();
        var doc = XDocument.Parse(Crypto.Sign(Model(InvoiceKind.Simplified, ZatcaDocumentType.CreditNote), key, token, DateTime.UtcNow).Xml);
        XNamespace cbc = ZatcaUbl.Cbc, cac = ZatcaUbl.Cac;
        Assert.Equal("381", doc.Descendants(cbc + "InvoiceTypeCode").Single().Value);
        Assert.Equal("MAIN-2026-000001", doc.Descendants(cac + "BillingReference").Single().Descendants(cbc + "ID").Single().Value);
        Assert.Equal("Wrong nozzle", doc.Descendants(cbc + "InstructionNote").Single().Value);
    }

    [Fact]
    public void Secrets_round_trip_and_tampering_is_detected()
    {
        var p = new SecretProtector(Options.Create(new ZatcaOptions { KeyEncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }));
        Assert.True(p.IsConfigured);
        var stored = p.Protect("top secret"u8.ToArray());
        Assert.DoesNotContain("top secret", stored);
        Assert.Equal("top secret", Encoding.UTF8.GetString(p.Unprotect(stored)));
        var raw = Convert.FromBase64String(stored[3..]);
        raw[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => p.Unprotect("v1:" + Convert.ToBase64String(raw)));
        Assert.False(new SecretProtector(Options.Create(new ZatcaOptions { KeyEncryptionKey = "short" })).IsConfigured);
    }

    [Theory]
    [InlineData("CASH", "10")]
    [InlineData("MADA", "48")]
    [InlineData("VISA_CARD", "48")]
    [InlineData("BANK_TRANSFER", "42")]
    [InlineData("FLEET", "30")]
    [InlineData("VOUCHER", "1")]
    public void Payment_methods_map_to_untdid_4461(string method, string code) =>
        Assert.Equal(code, ZatcaModelFactory.PaymentMeansCode(method));
}

/// <summary>Onboarding, signing sales, credit notes, sending with retries and the monitor, against a fake Fatoora.</summary>
public sealed class Phase9ZatcaTests : ApiTestBase
{
    private readonly FakeZatcaGateway _fatoora = new();
    private HttpClient _admin = null!;
    private Guid _branch;
    private Guid _nozzle;

    public Phase9ZatcaTests()
    {
        Factory.Settings["Zatca:Phase2Enabled"] = "true";
        Factory.Settings["Zatca:Environment"] = "Sandbox";
        Factory.Settings["Zatca:KeyEncryptionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        Factory.Settings["Zatca:SubmitEnabled"] = "false";
        Factory.OverrideServices = s =>
        {
            s.RemoveAll<IZatcaGateway>();
            s.AddSingleton<IZatcaGateway>(_fatoora);
        };
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _admin = await Factory.CreateAdminClientAsync();
        _branch = (await _admin.GetFromJsonAsync<PagedResult<BranchDto>>("/api/branches", Json.Options))!.Items.Single(b => b.Code == "MAIN").Id;
        var g91 = (await _admin.GetFromJsonAsync<List<FuelProductDto>>("/api/fuel-products", Json.Options))!.Single(f => f.Code == "GASOLINE_91").Id;
        var tank = (await Read<TankDto>(await _admin.PostAsJsonAsync("/api/tanks", new CreateTankRequest(_branch, 1, g91, 40000, 5000, 20000), Json.Options))).Id;
        var d = await Read<DispenserDto>(await _admin.PostAsJsonAsync("/api/dispensers", new SaveDispenserRequest(_branch, 1, null, null), Json.Options));
        _nozzle = (await Read<DispenserDto>(await _admin.PostAsJsonAsync($"/api/dispensers/{d.Id}/nozzles", new SaveNozzleRequest(1, tank, 0m), Json.Options))).Nozzles.Single().Id;
        (await _admin.PostAsJsonAsync("/api/fuel-prices", new SetFuelPriceRequest([_branch], g91, 2.33m, null, null), Json.Options)).EnsureSuccessStatusCode();
        await Read<ShiftDto>(await _admin.PostAsJsonAsync("/api/shifts", new OpenShiftRequest(_branch, 0, null, null), Json.Options));
    }

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"{res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json.Options))!;
    }

    private async Task CompleteSellerDetailsAsync()
    {
        (await _admin.PutAsJsonAsync("/api/company", new UpdateCompanyRequest("Test Fuel Co", "شركة وقود الاختبار", "399999999900003", "1010010000",
            "King Fahd Road", "Riyadh", null, null), Json.Options)).EnsureSuccessStatusCode();
        (await _admin.PutAsJsonAsync($"/api/branches/{_branch}", new SaveBranchRequest("MAIN", "Main branch", "الفرع الرئيسي", "King Fahd Road", "Riyadh",
            null, "1234", "Al Olaya", "12345"), Json.Options)).EnsureSuccessStatusCode();
    }

    private async Task<ZatcaDeviceDto> OnboardAsync()
    {
        await CompleteSellerDetailsAsync();
        var unit = await Read<ZatcaDeviceDto>(await _admin.PostAsJsonAsync("/api/zatca/units", new StartOnboardingRequest(_branch), Json.Options));
        return await Read<ZatcaDeviceDto>(await _admin.PostAsJsonAsync($"/api/zatca/units/{unit.Id}/onboard", new OtpRequest(FakeZatcaGateway.ValidOtp), Json.Options));
    }

    private Task<HttpResponseMessage> SellAsync(decimal litres, string? vat = null, BuyerAddressRequest? address = null) =>
        _admin.PostAsJsonAsync("/api/sales", new CreateSaleRequest(_branch, Guid.NewGuid(), [new SaleLineRequest(_nozzle, litres, null)],
            [new SalePaymentRequest("CASH", Math.Round(litres * 2.33m, 2), null)], vat is null ? null : "Fleet Co", vat, address), Json.Options);

    private async Task<int> SendDueAsync()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IZatcaDocumentService>().SubmitDueAsync(50);
    }

    private async Task<ZatcaDocument> DocAsync(Guid id)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().ZatcaDocuments.AsNoTracking().SingleAsync(d => d.Id == id);
    }

    [Fact]
    public async Task Onboarding_needs_seller_details_then_runs_every_step_with_the_otp()
    {
        var setup = await Read<ZatcaSetupDto>(await _admin.GetAsync("/api/zatca/units"));
        Assert.True(setup.KeyConfigured);
        Assert.Contains("buildingNumber", setup.Branches.Single().Missing);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync("/api/zatca/units", new StartOnboardingRequest(_branch), Json.Options)).StatusCode);

        await CompleteSellerDetailsAsync();
        var unit = await Read<ZatcaDeviceDto>(await _admin.PostAsJsonAsync("/api/zatca/units", new StartOnboardingRequest(_branch), Json.Options));
        Assert.Equal(ZatcaDeviceStatus.CsrCreated, unit.Status);

        // A bad OTP is ZATCA's answer shown as-is; the unit stays where it was and can be tried again.
        var bad = await _admin.PostAsJsonAsync($"/api/zatca/units/{unit.Id}/onboard", new OtpRequest("000000"), Json.Options);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Contains("Invalid-OTP", await bad.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync($"/api/zatca/units/{unit.Id}/onboard", new OtpRequest("12a"), Json.Options)).StatusCode);

        var active = await Read<ZatcaDeviceDto>(await _admin.PostAsJsonAsync($"/api/zatca/units/{unit.Id}/onboard", new OtpRequest(FakeZatcaGateway.ValidOtp), Json.Options));
        Assert.Equal(ZatcaDeviceStatus.Active, active.Status);
        Assert.Null(active.LastError);
        Assert.NotNull(active.CertificateExpiresAt);
        Assert.Equal(["standard", "standard", "standard", "simplified", "simplified", "simplified"], _fatoora.ComplianceKinds);

        // Keys and secrets never leave the server, and are stored encrypted.
        var json = await _admin.GetStringAsync("/api/zatca/units");
        Assert.DoesNotContain("secret", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PrivateKey", json, StringComparison.OrdinalIgnoreCase);
        using (var scope = Factory.Services.CreateScope())
        {
            var d = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ZatcaDevices.SingleAsync(x => x.Id == unit.Id);
            Assert.StartsWith("v1:", d.PrivateKeyEncrypted);
            Assert.StartsWith("v1:", d.ProductionSecretEncrypted);
            Assert.DoesNotContain("production-secret", d.ProductionSecretEncrypted);
        }

        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PostAsJsonAsync("/api/zatca/units", new StartOnboardingRequest(_branch), Json.Options)).StatusCode);
        var renewed = await Read<ZatcaDeviceDto>(await _admin.PostAsJsonAsync($"/api/zatca/units/{unit.Id}/renew", new OtpRequest(FakeZatcaGateway.ValidOtp), Json.Options));
        Assert.True(renewed.CertificateExpiresAt > active.CertificateExpiresAt);
    }

    [Fact]
    public async Task Sales_are_signed_in_one_chain_reported_and_voids_become_credit_notes()
    {
        await OnboardAsync();
        var first = await Read<SaleDto>(await SellAsync(20));
        var second = await Read<SaleDto>(await SellAsync(10));
        Assert.Equal(1, first.EInvoice!.Icv);
        Assert.Equal(2, second.EInvoice!.Icv);
        Assert.Equal(ZatcaDocumentStatus.Pending, first.EInvoice.Status);
        Assert.NotNull(first.EInvoice.QrCode);
        Assert.NotEqual(first.QrCode, first.EInvoice.QrCode);

        var d1 = await DocAsync(first.EInvoice.DocumentId);
        var d2 = await DocAsync(second.EInvoice.DocumentId);
        Assert.Equal(InvoiceHashChain.Genesis, d1.PreviousHash);
        Assert.Equal(d1.InvoiceHash, d2.PreviousHash);
        Assert.Contains("<cbc:UUID>2</cbc:UUID>", d2.Xml);

        Assert.Equal(2, await SendDueAsync());
        Assert.Equal(ZatcaDocumentStatus.Reported, (await DocAsync(d1.Id)).Status);
        Assert.All(_fatoora.Submitted, s => Assert.Equal("reporting", s.Kind));

        var voided = await Read<SaleDto>(await _admin.PostAsJsonAsync($"/api/sales/{first.Id}/void", new VoidSaleRequest("Wrong nozzle"), Json.Options));
        Assert.NotNull(voided.EInvoice!.CreditNoteId);
        var cn = await DocAsync(voided.EInvoice.CreditNoteId!.Value);
        Assert.Equal(ZatcaDocumentType.CreditNote, cn.Type);
        Assert.Equal(3, cn.Icv);
        Assert.Equal(d2.InvoiceHash, cn.PreviousHash);
        Assert.Equal(first.Number + "-CN", cn.Number);
        Assert.Contains($"<cac:BillingReference><cac:InvoiceDocumentReference><cbc:ID>{first.Number}</cbc:ID>", cn.Xml);
    }

    [Fact]
    public async Task Tax_invoices_need_the_buyer_address_and_are_cleared_with_zatcas_qr()
    {
        await OnboardAsync();
        var noAddress = await SellAsync(30, "300000000000003");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noAddress.StatusCode);
        Assert.Contains("address", await noAddress.Content.ReadAsStringAsync());

        var sale = await Read<SaleDto>(await SellAsync(30, "300000000000003", new BuyerAddressRequest("Olaya St", "4321", "Al Malaz", "Riyadh", "11564")));
        Assert.Equal(InvoiceKind.Standard, sale.Kind);
        Assert.Null(sale.EInvoice!.QrCode);
        Assert.Equal("4321", sale.CustomerAddress!.BuildingNumber);

        await SendDueAsync();
        var cleared = await Read<SaleDto>(await _admin.GetAsync($"/api/sales/{sale.Id}"));
        Assert.Equal(ZatcaDocumentStatus.Cleared, cleared.EInvoice!.Status);
        Assert.Equal("Q0xFQVJFRA==", cleared.EInvoice.QrCode);
        Assert.Equal("clearance", _fatoora.Submitted.Single().Kind);
    }

    [Fact]
    public async Task Temporary_failures_are_retried_later_and_rejections_are_final()
    {
        await OnboardAsync();
        _fatoora.NextSubmitResults.Enqueue(new ZatcaApiResult(0, null, [], null, "connection refused"));
        var sale = await Read<SaleDto>(await SellAsync(5));
        await SendDueAsync();
        var doc = await DocAsync(sale.EInvoice!.DocumentId);
        Assert.Equal(ZatcaDocumentStatus.Pending, doc.Status);
        Assert.Equal(1, doc.Attempts);
        Assert.True(doc.NextAttemptAt > DateTime.UtcNow.AddSeconds(30));
        Assert.Equal(0, await SendDueAsync());   // not due yet

        // A manager can send it now; this time ZATCA accepts it with a warning.
        _fatoora.NextSubmitResults.Enqueue(new ZatcaApiResult(202, "REPORTED", [new ZatcaMessage("WARNING", "BR-KSA-08", "Seller id")], null, null));
        var retried = await Read<ZatcaDocumentDto>(await _admin.PostAsync($"/api/zatca/documents/{doc.Id}/retry", null));
        Assert.Equal(ZatcaDocumentStatus.AcceptedWithWarnings, retried.Status);
        Assert.Equal("BR-KSA-08", retried.Messages.Single().Code);

        _fatoora.NextSubmitResults.Enqueue(new ZatcaApiResult(400, "NOT_REPORTED", [new ZatcaMessage("ERROR", "BR-KSA-37", "Bad address")], null, null));
        var bad = await Read<SaleDto>(await SellAsync(6));
        await SendDueAsync();
        Assert.Equal(ZatcaDocumentStatus.Rejected, (await DocAsync(bad.EInvoice!.DocumentId)).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsync($"/api/zatca/documents/{bad.EInvoice.DocumentId}/retry", null)).StatusCode);

        var list = await Read<PagedResult<ZatcaDocumentDto>>(await _admin.GetAsync($"/api/zatca/documents?branchId={_branch}&status=Rejected"));
        Assert.Equal(bad.Number, list.Items.Single().Number);
        var xml = await _admin.GetAsync($"/api/zatca/documents/{bad.EInvoice.DocumentId}/xml");
        Assert.Equal("application/xml", xml.Content.Headers.ContentType!.MediaType);

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var monitor = await Read<ZatcaComplianceDto>(await _admin.GetAsync($"/api/zatca/compliance?branchId={_branch}&from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}"));
        Assert.Equal(ZatcaCheckStatus.Fail, monitor.InvoiceChecks.Single(c => c.Code == "rejected").Status);
        Assert.Equal(ZatcaCheckStatus.Pass, monitor.InvoiceChecks.Single(c => c.Code == "onboarding").Status);
        Assert.Equal(ZatcaCheckStatus.Info, monitor.InvoiceChecks.Single(c => c.Code == "warnings").Status);
        Assert.Equal(1, monitor.Phase2!.Rejected);
        Assert.Equal("Active", monitor.Phase2.DeviceStatus);
    }

    [Fact]
    public async Task Without_an_active_unit_sales_carry_on_unsigned_and_the_monitor_says_so()
    {
        var sale = await Read<SaleDto>(await SellAsync(8));
        Assert.Null(sale.EInvoice);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
        var monitor = await Read<ZatcaComplianceDto>(await _admin.GetAsync($"/api/zatca/compliance?branchId={_branch}&from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}"));
        Assert.Equal(ZatcaCheckStatus.Fail, monitor.InvoiceChecks.Single(c => c.Code == "onboarding").Status);
        Assert.Equal(ZatcaCheckStatus.Fail, monitor.Seller.Single(c => c.Code == "nationalAddress").Status);
    }

    [Fact]
    public async Task Only_admins_onboard_and_cashiers_cannot_see_documents()
    {
        (await _admin.PostAsJsonAsync("/api/users", new CreateUserRequest("M", "m9@test.local", "Manager123", null, UserRole.Manager, [_branch]), Json.Options)).EnsureSuccessStatusCode();
        (await _admin.PostAsJsonAsync("/api/users", new CreateUserRequest("C", "c9@test.local", "Cashier123", null, UserRole.Cashier, [_branch]), Json.Options)).EnsureSuccessStatusCode();
        var manager = await Factory.CreateClientAsAsync("m9@test.local", "Manager123");
        var cashier = await Factory.CreateClientAsAsync("c9@test.local", "Cashier123");
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/zatca/units")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"/api/zatca/documents?branchId={_branch}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/zatca/documents?branchId={_branch}")).StatusCode);
    }
}

/// <summary>
/// Phase 2 off (the default): nothing is signed and the app behaves as before.
/// </summary>
public sealed class Phase9ZatcaOffTests : ApiTestBase
{
    [Fact]
    public async Task Phase_2_off_signs_nothing_but_onboarding_is_refused_without_settings()
    {
        var admin = await Factory.CreateAdminClientAsync();
        var setup = await (await admin.GetAsync("/api/zatca/units")).Content.ReadFromJsonAsync<ZatcaSetupDto>(Json.Options);
        Assert.False(setup!.Phase2Enabled);
        Assert.False(setup.EnvironmentValid);
        var branch = setup.Branches.Single().BranchId;
        var res = await admin.PostAsJsonAsync("/api/zatca/units", new StartOnboardingRequest(branch), Json.Options);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Contains("Zatca:Environment", await res.Content.ReadAsStringAsync());
    }
}
