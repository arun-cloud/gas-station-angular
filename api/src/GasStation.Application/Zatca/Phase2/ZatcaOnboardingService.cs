using System.Text;
using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GasStation.Application.Zatca.Phase2;

/// <summary>
/// Onboards one e-invoicing unit per branch with ZATCA: key pair and CSR, compliance CSID (with the OTP from the
/// Fatoora portal), the compliance invoices, then the production CSID. Admins only.
/// </summary>
public sealed class ZatcaOnboardingService(
    IAppDbContext db, ICurrentUser user, IOptions<ZatcaOptions> options, IZatcaCrypto crypto, IZatcaGateway gateway,
    ISecretProtector secrets, TimeProvider clock, ILogger<ZatcaOnboardingService> log) : IZatcaOnboardingService
{
    private static readonly string[] Environments = ["Sandbox", "Simulation", "Production"];

    private ZatcaOptions Options => options.Value;
    private bool EnvironmentValid => Environments.Contains(Options.Environment);

    public async Task<ZatcaSetupDto> GetSetupAsync(CancellationToken ct = default)
    {
        EnsureAdmin();
        var branches = await db.Branches.AsNoTracking().Include(b => b.Company).Where(b => b.IsActive).OrderBy(b => b.Code).ToListAsync(ct);
        var devices = await db.ZatcaDevices.AsNoTracking().Where(d => d.Status != ZatcaDeviceStatus.Retired).ToListAsync(ct);
        var units = branches.Select(b => new ZatcaBranchUnitDto(b.Id, b.Code, b.Name, b.NameAr,
            devices.Where(d => d.BranchId == b.Id).OrderByDescending(d => d.CreatedAt).Select(ToDto).FirstOrDefault(),
            ZatcaModelFactory.Missing(b.Company!, b))).ToList();
        return new ZatcaSetupDto(Options.Phase2Enabled, Options.Environment, EnvironmentValid, secrets.IsConfigured, Options.InvoiceTypes, units);
    }

    public async Task<ZatcaDeviceDto> StartAsync(StartOnboardingRequest r, CancellationToken ct = default)
    {
        EnsureAdmin();
        EnsureConfigured();
        var branch = await db.Branches.Include(b => b.Company).FirstOrDefaultAsync(b => b.Id == r.BranchId, ct)
            ?? throw new NotFoundException("Branch", r.BranchId);
        if (!branch.IsActive) throw new BusinessRuleException("This branch is inactive.");
        var missing = ZatcaModelFactory.Missing(branch.Company!, branch);
        if (missing.Count > 0)
            throw new BusinessRuleException($"Complete the company and branch details first: {string.Join(", ", missing)}.");

        var current = await db.ZatcaDevices.Where(d => d.BranchId == branch.Id && d.Status != ZatcaDeviceStatus.Retired).ToListAsync(ct);
        if (current.Any(d => d.Status == ZatcaDeviceStatus.Active && d.Environment == Options.Environment))
            throw new ConflictException("This branch already has an active unit. Renew its certificate, or retire it first.");
        // A unit that never finished onboarding (or one from another environment) is replaced.
        foreach (var d in current) d.Status = ZatcaDeviceStatus.Retired;

        var company = branch.Company!;
        var serial = $"1-{Clean(Options.SolutionName)}|2-{Clean(Options.SolutionVersion)}|3-{Guid.NewGuid():D}";
        var commonName = $"EGS-{branch.Code}";
        var seller = ZatcaModelFactory.Seller(company, branch);
        var subject = new ZatcaCsrSubject(
            CommonName: Fit(commonName),
            SerialNumber: serial,
            OrganizationName: Fit(company.Name),
            OrganizationUnit: Fit(branch.Name),
            VatNumber: company.VatNumber.Trim(),
            InvoiceTypes: Options.InvoiceTypes,
            Address: Fit($"{seller.Address.BuildingNumber} {seller.Address.Street}, {seller.Address.City}"),
            BusinessCategory: Fit(Options.BusinessCategory),
            Environment: Options.Environment);
        var keyAndCsr = crypto.CreateKeyAndCsr(subject);

        var device = new ZatcaDevice
        {
            BranchId = branch.Id,
            Environment = Options.Environment,
            Status = ZatcaDeviceStatus.CsrCreated,
            CommonName = subject.CommonName,
            SerialNumber = serial,
            InvoiceTypes = Options.InvoiceTypes,
            PrivateKeyEncrypted = secrets.Protect(keyAndCsr.PrivateKeyPkcs8),
            CsrPem = keyAndCsr.CsrPem,
        };
        db.ZatcaDevices.Add(device);
        await db.SaveChangesAsync(ct);
        return ToDto(device);
    }

    public async Task<ZatcaDeviceDto> OnboardAsync(Guid deviceId, OtpRequest r, CancellationToken ct = default)
    {
        EnsureAdmin();
        EnsureConfigured();
        var device = await LoadAsync(deviceId, ct);
        if (device.Status == ZatcaDeviceStatus.Active) throw new ConflictException("This unit is already onboarded.");
        if (device.Status == ZatcaDeviceStatus.Retired) throw new BusinessRuleException("This unit is retired. Start a new one.");
        EnsureSameEnvironment(device);

        try
        {
            if (device.Status == ZatcaDeviceStatus.CsrCreated)
            {
                var ccsid = await gateway.RequestComplianceCsidAsync(device.Environment, device.CsrPem, r.Otp.Trim(), ct);
                device.ComplianceToken = ccsid.BinarySecurityToken;
                device.ComplianceSecretEncrypted = secrets.Protect(Encoding.UTF8.GetBytes(ccsid.Secret));
                device.ComplianceRequestId = ccsid.RequestId;
                device.Status = ZatcaDeviceStatus.ComplianceIssued;
                device.LastError = null;
                await db.SaveChangesAsync(ct);
            }
            if (device.Status == ZatcaDeviceStatus.ComplianceIssued)
            {
                await RunComplianceChecksAsync(device, ct);
                device.Status = ZatcaDeviceStatus.CompliancePassed;
                device.LastError = null;
                await db.SaveChangesAsync(ct);
            }
            if (device.Status == ZatcaDeviceStatus.CompliancePassed)
            {
                var pcsid = await gateway.RequestProductionCsidAsync(device.Environment, device.ComplianceToken!,
                    Secret(device.ComplianceSecretEncrypted!), device.ComplianceRequestId!, ct);
                SetProduction(device, pcsid);
                device.Status = ZatcaDeviceStatus.Active;
                device.ActivatedAt = clock.GetUtcNow().UtcDateTime;
                device.LastError = null;
                await db.SaveChangesAsync(ct);
                log.LogInformation("ZATCA unit {CommonName} is active in {Environment}", device.CommonName, device.Environment);
            }
        }
        catch (ZatcaApiException ex)
        {
            await FailAsync(device, ex.Message, ct);
            throw new BusinessRuleException(ex.Message);
        }
        return ToDto(device);
    }

    /// <summary>Signs and checks each compliance document; all must come back without errors.</summary>
    private async Task RunComplianceChecksAsync(ZatcaDevice device, CancellationToken ct)
    {
        var branch = await db.Branches.AsNoTracking().Include(b => b.Company).FirstAsync(b => b.Id == device.BranchId, ct);
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var key = secrets.Unprotect(device.PrivateKeyEncrypted);
        var secret = Secret(device.ComplianceSecretEncrypted!);
        var previous = InvoiceHashChain.Genesis;
        var samples = ZatcaModelFactory.ComplianceSamples(ZatcaModelFactory.Seller(branch.Company!, branch), device.InvoiceTypes,
            ZatcaModelFactory.ToLocal(now.AddMinutes(-1), settings.TimeZone), settings.VatRate);
        foreach (var sample in samples)
        {
            var model = sample with { PreviousHash = previous };
            var signed = crypto.Sign(model, key, device.ComplianceToken!, now);
            var result = await gateway.ComplianceCheckAsync(device.Environment, device.ComplianceToken!, secret, signed, model.Uuid, ct);
            var label = $"{model.Kind} {(model.IsDebitNote ? "debit note" : model.Type == ZatcaDocumentType.CreditNote ? "credit note" : "invoice")}";
            if (!result.Reached) throw new ZatcaApiException($"ZATCA could not be reached for the compliance check ({label}): {result.RawError}", 0);
            if (result.HttpStatus >= 300 || result.HasErrors)
            {
                var why = result.Messages.Count > 0
                    ? string.Join("; ", result.Messages.Where(m => m.Type == "ERROR").Select(m => $"{m.Code}: {m.Message}"))
                    : result.RawError ?? $"HTTP {result.HttpStatus}";
                throw new ZatcaApiException($"The compliance check for the {label} failed: {why}", result.HttpStatus);
            }
            previous = signed.InvoiceHash;
        }
    }

    public async Task<ZatcaDeviceDto> RenewAsync(Guid deviceId, OtpRequest r, CancellationToken ct = default)
    {
        EnsureAdmin();
        EnsureConfigured();
        var device = await LoadAsync(deviceId, ct);
        if (device.Status != ZatcaDeviceStatus.Active) throw new BusinessRuleException("Only an active unit can be renewed.");
        EnsureSameEnvironment(device);
        var branch = await db.Branches.AsNoTracking().Include(b => b.Company).FirstAsync(b => b.Id == device.BranchId, ct);
        var seller = ZatcaModelFactory.Seller(branch.Company!, branch);
        var keyAndCsr = crypto.CreateKeyAndCsr(new ZatcaCsrSubject(device.CommonName, device.SerialNumber, Fit(branch.Company!.Name),
            Fit(branch.Name), branch.Company.VatNumber.Trim(), device.InvoiceTypes,
            Fit($"{seller.Address.BuildingNumber} {seller.Address.Street}, {seller.Address.City}"), Fit(Options.BusinessCategory), device.Environment));
        try
        {
            var pcsid = await gateway.RenewProductionCsidAsync(device.Environment, device.ProductionToken!,
                Secret(device.ProductionSecretEncrypted!), keyAndCsr.CsrPem, r.Otp.Trim(), ct);
            // The new certificate belongs to the new key: both change together, in one save.
            device.PrivateKeyEncrypted = secrets.Protect(keyAndCsr.PrivateKeyPkcs8);
            device.CsrPem = keyAndCsr.CsrPem;
            SetProduction(device, pcsid);
            device.LastError = null;
            device.Version = Guid.NewGuid();
            await db.SaveChangesAsync(ct);
        }
        catch (ZatcaApiException ex)
        {
            await FailAsync(device, ex.Message, ct);
            throw new BusinessRuleException(ex.Message);
        }
        return ToDto(device);
    }

    public async Task<ZatcaDeviceDto> RetireAsync(Guid deviceId, CancellationToken ct = default)
    {
        EnsureAdmin();
        var device = await LoadAsync(deviceId, ct);
        device.Status = ZatcaDeviceStatus.Retired;
        device.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        return ToDto(device);
    }

    private void SetProduction(ZatcaDevice device, ZatcaCsidResponse pcsid)
    {
        device.ProductionToken = pcsid.BinarySecurityToken;
        device.ProductionSecretEncrypted = secrets.Protect(Encoding.UTF8.GetBytes(pcsid.Secret));
        device.ProductionRequestId = pcsid.RequestId;
        device.CertificateExpiresAt = crypto.CertificateNotAfter(pcsid.BinarySecurityToken);
    }

    private async Task FailAsync(ZatcaDevice device, string message, CancellationToken ct)
    {
        device.LastError = message.Length > 1000 ? message[..1000] : message;
        await db.SaveChangesAsync(ct);
    }

    private async Task<ZatcaDevice> LoadAsync(Guid id, CancellationToken ct) =>
        await db.ZatcaDevices.FirstOrDefaultAsync(d => d.Id == id, ct) ?? throw new NotFoundException("E-invoicing unit", id);

    private string Secret(string encrypted) => Encoding.UTF8.GetString(secrets.Unprotect(encrypted));

    private void EnsureAdmin()
    {
        if (!user.IsAdmin) throw new ForbiddenException();
    }

    private void EnsureConfigured()
    {
        if (!EnvironmentValid)
            throw new BusinessRuleException("Set Zatca:Environment to Sandbox, Simulation or Production before onboarding.");
        if (!secrets.IsConfigured)
            throw new BusinessRuleException("Set Zatca:KeyEncryptionKey (Base64 of 32 random bytes) before onboarding.");
    }

    private void EnsureSameEnvironment(ZatcaDevice device)
    {
        if (device.Environment != Options.Environment)
            throw new BusinessRuleException($"This unit was onboarded in {device.Environment}; the app is set to {Options.Environment}. Start a new unit.");
    }

    /// <summary>CSR values must stay within 64 bytes (ZATCA's limit).</summary>
    private static string Fit(string value)
    {
        var v = value.Trim();
        while (Encoding.UTF8.GetByteCount(v) > 64) v = v[..^1];
        return v;
    }

    private static string Clean(string value) => new(value.Where(c => c != '|').ToArray());

    private static ZatcaDeviceDto ToDto(ZatcaDevice d) => new(d.Id, d.Environment, d.Status, d.CommonName, d.SerialNumber, d.InvoiceTypes,
        d.CreatedAt, d.ActivatedAt, d.CertificateExpiresAt, d.LastIcv, d.LastError);
}
