using System.Text;
using System.Text.Json;
using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GasStation.Application.Zatca.Phase2;

/// <summary>
/// Sends signed documents to Fatoora (reporting for simplified, clearance for standard) and records the answer.
/// Temporary failures (no connection, timeouts, 429, 5xx, 401) are retried with a growing delay; a 400 with errors
/// is final (Rejected) because sending the same document again cannot succeed.
/// </summary>
public sealed class ZatcaDocumentService(
    IAppDbContext db, IBranchAccessService access, IZatcaCrypto crypto, IZatcaGateway gateway, ISecretProtector secrets,
    TimeProvider clock, ILogger<ZatcaDocumentService> log) : IZatcaDocumentService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    /// <summary>Delays after the 1st, 2nd, ... failed attempt; the last one repeats.</summary>
    private static readonly TimeSpan[] Backoff =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30), TimeSpan.FromHours(1)];

    public async Task<PagedResult<ZatcaDocumentDto>> ListAsync(ZatcaDocumentQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var query = db.ZatcaDocuments.AsNoTracking().Where(d => d.BranchId == q.BranchId);
        if (q.Status is { } s) query = query.Where(d => d.Status == s);
        if (q.From is { } from) query = query.Where(d => d.SaleInvoice!.BusinessDay >= from);
        if (q.To is { } to) query = query.Where(d => d.SaleInvoice!.BusinessDay <= to);
        if (!string.IsNullOrWhiteSpace(q.Search)) query = query.Where(d => d.Number.Contains(q.Search.Trim()));
        var total = await query.CountAsync(ct);
        var page = await query.OrderByDescending(d => d.Icv).ThenByDescending(d => d.CreatedAt)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        return new PagedResult<ZatcaDocumentDto>(page.Select(ToDto).ToList(), q.SafePage, q.SafePageSize, total);
    }

    public async Task<ZatcaXmlDto> GetXmlAsync(Guid id, CancellationToken ct = default)
    {
        var doc = await db.ZatcaDocuments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct) ?? throw new NotFoundException("E-invoice", id);
        await access.EnsureAccessAsync(doc.BranchId, ct);
        return new ZatcaXmlDto($"{doc.Number}.xml", doc.Xml);
    }

    public async Task<ZatcaDocumentDto> RetryAsync(Guid id, CancellationToken ct = default)
    {
        var doc = await db.ZatcaDocuments.Include(d => d.Device).FirstOrDefaultAsync(d => d.Id == id, ct) ?? throw new NotFoundException("E-invoice", id);
        await access.EnsureAccessAsync(doc.BranchId, ct);
        if (doc.Status != ZatcaDocumentStatus.Pending)
            throw new BusinessRuleException(doc.Status == ZatcaDocumentStatus.Rejected
                ? "ZATCA rejected this document; sending it again will not change that. Correct the cause and issue a new sale."
                : "This document has already been accepted by ZATCA.");
        await SubmitAsync(doc, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(doc);
    }

    public async Task<int> SubmitDueAsync(int batchSize, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var due = await db.ZatcaDocuments.Include(d => d.Device)
            .Where(d => d.Status == ZatcaDocumentStatus.Pending && (d.NextAttemptAt == null || d.NextAttemptAt <= now))
            .OrderBy(d => d.DeviceId).ThenBy(d => d.Icv).Take(batchSize).ToListAsync(ct);
        foreach (var doc in due)
        {
            await SubmitAsync(doc, ct);
            // Saved one by one, so a crash part-way never loses an answer ZATCA already gave.
            await db.SaveChangesAsync(ct);
        }
        return due.Count;
    }

    private async Task SubmitAsync(ZatcaDocument doc, CancellationToken ct)
    {
        var device = doc.Device!;
        var now = clock.GetUtcNow().UtcDateTime;
        doc.Attempts++;
        doc.LastAttemptAt = now;

        if (device.ProductionToken is null || device.ProductionSecretEncrypted is null)
        {
            Retry(doc, now, 0, [new ZatcaMessage("ERROR", "no-csid", "The unit has no production CSID.")]);
            return;
        }

        var signed = new ZatcaSignedDocument(doc.Xml, doc.InvoiceHash, doc.QrCode);
        var secret = Encoding.UTF8.GetString(secrets.Unprotect(device.ProductionSecretEncrypted));
        var result = doc.Kind == InvoiceKind.Standard
            ? await gateway.ClearAsync(device.Environment, device.ProductionToken, secret, signed, doc.Uuid, ct)
            : await gateway.ReportAsync(device.Environment, device.ProductionToken, secret, signed, doc.Uuid, ct);

        doc.LastHttpStatus = result.HttpStatus;
        var messages = result.Messages.ToList();
        if (result.RawError is not null && messages.Count == 0) messages.Add(new ZatcaMessage("ERROR", $"http-{result.HttpStatus}", result.RawError));

        switch (result.HttpStatus)
        {
            case 200 or 202 when !result.HasErrors:
                Accept(doc, now, result, messages);
                break;
            case 409:
                // Already received earlier (our earlier attempt reached ZATCA but its answer was lost).
                messages.Add(new ZatcaMessage("WARNING", "already-submitted", "ZATCA already had this document."));
                Accept(doc, now, result, messages);
                break;
            case 400:
            case 200 or 202:
                doc.Status = ZatcaDocumentStatus.Rejected;
                doc.CompletedAt = now;
                doc.NextAttemptAt = null;
                doc.Messages = Serialize(messages);
                log.LogWarning("ZATCA rejected {Number} (ICV {Icv}): {Codes}", doc.Number, doc.Icv,
                    string.Join(", ", messages.Where(m => m.Type == "ERROR").Select(m => m.Code)));
                break;
            default:
                // 0 (not reached), 401/403 (credentials), 429, 5xx, 303 and anything unexpected: try again later.
                Retry(doc, now, result.HttpStatus, messages);
                break;
        }
    }

    private void Accept(ZatcaDocument doc, DateTime now, ZatcaApiResult result, List<ZatcaMessage> messages)
    {
        var warnings = messages.Any(m => m.Type == "WARNING");
        if (doc.Kind == InvoiceKind.Standard && result.ClearedInvoiceBase64 is { Length: > 0 } cleared)
        {
            // The cleared document carries ZATCA's own stamp and QR; it is the one to give the buyer.
            doc.Xml = Encoding.UTF8.GetString(Convert.FromBase64String(cleared));
            doc.QrCode = crypto.ReadQr(doc.Xml);
        }
        doc.Status = warnings ? ZatcaDocumentStatus.AcceptedWithWarnings
            : doc.Kind == InvoiceKind.Standard ? ZatcaDocumentStatus.Cleared : ZatcaDocumentStatus.Reported;
        doc.CompletedAt = now;
        doc.NextAttemptAt = null;
        doc.Messages = messages.Count > 0 ? Serialize(messages) : null;
    }

    private void Retry(ZatcaDocument doc, DateTime now, int httpStatus, List<ZatcaMessage> messages)
    {
        doc.NextAttemptAt = now + Backoff[Math.Min(doc.Attempts, Backoff.Length) - 1];
        doc.Messages = messages.Count > 0 ? Serialize(messages) : doc.Messages;
        log.LogWarning("ZATCA did not accept {Number} yet (HTTP {Status}, attempt {Attempt}); next try at {Next:u}",
            doc.Number, httpStatus, doc.Attempts, doc.NextAttemptAt);
    }

    private static string Serialize(List<ZatcaMessage> messages)
    {
        var json = JsonSerializer.Serialize(messages.Take(30), Json);
        return json.Length <= 8000 ? json : JsonSerializer.Serialize(messages.Take(5), Json);
    }

    public static IReadOnlyList<ZatcaMessage> ParseMessages(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<ZatcaMessage>>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }

    private static ZatcaDocumentDto ToDto(ZatcaDocument d) => new(d.Id, d.SaleInvoiceId, d.Number, d.Type, d.Kind, d.Icv, d.Uuid,
        d.Status, d.Attempts, d.CreatedAt, d.LastAttemptAt, d.NextAttemptAt, d.CompletedAt, d.LastHttpStatus, ParseMessages(d.Messages));
}
