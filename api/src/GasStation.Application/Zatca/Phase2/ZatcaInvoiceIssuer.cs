using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GasStation.Application.Zatca.Phase2;

public sealed class ZatcaInvoiceIssuer(
    IAppDbContext db, IOptions<ZatcaOptions> options, IZatcaCrypto crypto, ISecretProtector secrets, TimeProvider clock,
    ILogger<ZatcaInvoiceIssuer> log) : IZatcaInvoiceIssuer
{
    public async Task<bool> IsActiveAsync(Guid branchId, CancellationToken ct = default) =>
        options.Value.Phase2Enabled && await ActiveDevices(branchId).AnyAsync(ct);

    private IQueryable<ZatcaDevice> ActiveDevices(Guid branchId)
    {
        var env = options.Value.Environment;
        return db.ZatcaDevices.Where(d => d.BranchId == branchId && d.Status == ZatcaDeviceStatus.Active && d.Environment == env);
    }

    public async Task<ZatcaDocument?> IssueAsync(SaleInvoice sale, ZatcaDocumentType type, CancellationToken ct = default)
    {
        if (!options.Value.Phase2Enabled) return null;
        // Tracked: the counter and last hash change in the same save as the sale (the row version guards concurrent tills).
        var device = await ActiveDevices(sale.BranchId).OrderByDescending(d => d.ActivatedAt).FirstOrDefaultAsync(ct);
        if (device is null || device.ProductionToken is null) return null;

        var branch = await db.Branches.AsNoTracking().Include(b => b.Company).FirstAsync(b => b.Id == sale.BranchId, ct);
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);

        var uuid = Guid.NewGuid();
        var icv = device.LastIcv + 1;
        var previousHash = device.LastInvoiceHash ?? InvoiceHashChain.Genesis;
        var model = ZatcaModelFactory.FromSale(sale, type, ZatcaModelFactory.Seller(branch.Company!, branch), settings.TimeZone,
            uuid, icv, previousHash, settings.Currency);
        var now = clock.GetUtcNow().UtcDateTime;
        ZatcaSignedDocument signed;
        try
        {
            signed = crypto.Sign(model, secrets.Unprotect(device.PrivateKeyEncrypted), device.ProductionToken, now);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A fuel sale is never refused because signing failed (for example a changed Zatca:KeyEncryptionKey).
            // The sale is kept, the monitor lists it as not signed, and the alert scan raises it.
            log.LogError(ex, "Could not sign {Number} for ZATCA with unit {Unit}", model.Number, device.CommonName);
            return null;
        }

        device.LastIcv = icv;
        device.LastInvoiceHash = signed.InvoiceHash;
        device.Version = Guid.NewGuid();

        var doc = new ZatcaDocument
        {
            BranchId = sale.BranchId,
            DeviceId = device.Id,
            SaleInvoiceId = sale.Id,
            Type = type,
            Kind = sale.Kind,
            Number = model.Number,
            Uuid = uuid,
            Icv = icv,
            InvoiceHash = signed.InvoiceHash,
            PreviousHash = previousHash,
            Xml = signed.Xml,
            QrCode = signed.QrCode,
            Status = ZatcaDocumentStatus.Pending,
            NextAttemptAt = now,
        };
        db.ZatcaDocuments.Add(doc);
        return doc;
    }
}
