using System.Globalization;
using System.Text.RegularExpressions;
using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GasStation.Application.Zatca;

/// <summary>
/// Checks a branch's invoices against the ZATCA e-invoicing rules the app is responsible for: seller details,
/// unbroken numbering, an intact hash chain, consistent totals, buyer VAT numbers on tax invoices and reasons on voids.
/// </summary>
public sealed partial class ZatcaMonitorService(IAppDbContext db, IBranchAccessService access, IOptions<ZatcaOptions> options, TimeProvider clock)
    : IZatcaMonitorService
{
    private const int MaxExamples = 20;
    private const decimal Tolerance = 0.01m;

    [GeneratedRegex("^3[0-9]{13}3$")]
    private static partial Regex VatNumber();

    public async Task<ZatcaComplianceDto> CheckAsync(ZatcaQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        if (q.To < q.From) throw new BusinessRuleException("The end date is before the start date.");
        if (q.To.DayNumber - q.From.DayNumber + 1 > options.Value.MaxRangeDays)
            throw new BusinessRuleException($"Choose a range of {options.Value.MaxRangeDays} days or less.");
        return await CheckForSystemAsync(q, ct);
    }

    public async Task<ZatcaComplianceDto> CheckForSystemAsync(ZatcaQuery q, CancellationToken ct = default)
    {
        var branch = await db.Branches.AsNoTracking().Include(b => b.Company).FirstOrDefaultAsync(b => b.Id == q.BranchId, ct)
            ?? throw new NotFoundException("Branch", q.BranchId);
        var company = branch.Company!;

        var invoices = await db.SaleInvoices.AsNoTracking().Include(i => i.Lines)
            .Where(i => i.BranchId == q.BranchId && i.BusinessDay >= q.From && i.BusinessDay <= q.To)
            .ToListAsync(ct);

        var seller = SellerChecks(company, branch);
        var checks = new List<ZatcaCheckDto>
        {
            await SequenceCheckAsync(q.BranchId, invoices, ct),
        };
        checks.AddRange(await ChainChecksAsync(q.BranchId, invoices, ct));
        checks.Add(TotalsCheck(invoices));
        checks.Add(Check("buyerVat", ZatcaCheckStatus.Fail, invoices
            .Where(i => i.Kind == InvoiceKind.Standard && (i.CustomerVatNumber is null || !VatNumber().IsMatch(i.CustomerVatNumber)))
            .Select(i => new ZatcaIssueDto(i.Id, i.Number, i.CustomerVatNumber))));
        checks.Add(Check("voidReason", ZatcaCheckStatus.Warning, invoices
            .Where(i => i.Status == InvoiceStatus.Voided && string.IsNullOrWhiteSpace(i.VoidReason))
            .Select(i => new ZatcaIssueDto(i.Id, i.Number, null))));

        ZatcaPhase2SummaryDto? phase2 = null;
        if (options.Value.Phase2Enabled)
        {
            if (!Phase2.ZatcaModelFactory.IsDigits(branch.BuildingNumber, 4) || string.IsNullOrWhiteSpace(branch.District)
                || !Phase2.ZatcaModelFactory.IsDigits(branch.PostalCode, 5))
                seller.Add(Check("nationalAddress", ZatcaCheckStatus.Fail, [new ZatcaIssueDto(null, null, branch.Code)]));
            else seller.Add(Check("nationalAddress", ZatcaCheckStatus.Fail, []));
            phase2 = await Phase2ChecksAsync(q, invoices, checks, ct);
        }

        return new ZatcaComplianceDto(q.From, q.To, invoices.Count,
            invoices.Count(i => i.Kind == InvoiceKind.Simplified), invoices.Count(i => i.Kind == InvoiceKind.Standard),
            invoices.Count(i => i.Status == InvoiceStatus.Voided), invoices.Count(i => i.InvoiceHash is not null),
            seller, checks, options.Value.Phase2Enabled, options.Value.Environment, phase2);
    }

    /// <summary>
    /// Phase 2: the branch has an active unit with a certificate that is not about to expire, every sale since the unit
    /// went live was signed, and ZATCA has accepted the documents. Simplified documents must reach ZATCA within 24 hours.
    /// </summary>
    private async Task<ZatcaPhase2SummaryDto> Phase2ChecksAsync(ZatcaQuery q, List<SaleInvoice> invoices, List<ZatcaCheckDto> checks, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var env = options.Value.Environment;
        var device = await db.ZatcaDevices.AsNoTracking()
            .Where(d => d.BranchId == q.BranchId && d.Status == ZatcaDeviceStatus.Active && d.Environment == env)
            .OrderByDescending(d => d.ActivatedAt).FirstOrDefaultAsync(ct);
        var latest = device ?? await db.ZatcaDevices.AsNoTracking()
            .Where(d => d.BranchId == q.BranchId && d.Status != ZatcaDeviceStatus.Retired).OrderByDescending(d => d.CreatedAt).FirstOrDefaultAsync(ct);

        if (device is null)
            checks.Add(Check("onboarding", ZatcaCheckStatus.Fail, [new ZatcaIssueDto(null, null, latest?.Status.ToString() ?? "none")]));
        else if (device.CertificateExpiresAt is { } exp && exp <= now.AddDays(30))
            checks.Add(Check("onboarding", ZatcaCheckStatus.Warning, [new ZatcaIssueDto(null, null, exp.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))]));
        else checks.Add(Check("onboarding", ZatcaCheckStatus.Fail, []));

        var ids = invoices.Select(i => i.Id).ToList();
        var docs = await db.ZatcaDocuments.AsNoTracking().Where(d => ids.Contains(d.SaleInvoiceId))
            .Select(d => new { d.Id, d.SaleInvoiceId, d.Number, d.Type, d.Kind, d.Status, d.CreatedAt, d.Messages }).ToListAsync(ct);
        var signedSales = docs.Where(d => d.Type == ZatcaDocumentType.Invoice).Select(d => d.SaleInvoiceId).ToHashSet();

        checks.Add(Check("notSigned", ZatcaCheckStatus.Warning, device?.ActivatedAt is { } live
            ? invoices.Where(i => i.IssuedAt >= live && !signedSales.Contains(i.Id)).OrderBy(i => i.Sequence).Select(i => new ZatcaIssueDto(i.Id, i.Number, null))
            : []));

        var pending = docs.Where(d => d.Status == ZatcaDocumentStatus.Pending).ToList();
        var late = pending.Where(d => d.CreatedAt <= now.AddHours(-24)).ToList();
        checks.Add(Check("pending", late.Count > 0 ? ZatcaCheckStatus.Fail : ZatcaCheckStatus.Warning,
            (late.Count > 0 ? late : pending).OrderBy(d => d.CreatedAt).Select(d => new ZatcaIssueDto(d.SaleInvoiceId, d.Number, d.Kind.ToString()))));
        checks.Add(Check("rejected", ZatcaCheckStatus.Fail, docs.Where(d => d.Status == ZatcaDocumentStatus.Rejected)
            .Select(d => new ZatcaIssueDto(d.SaleInvoiceId, d.Number, FirstCode(d.Messages)))));
        checks.Add(Check("warnings", ZatcaCheckStatus.Info, docs.Where(d => d.Status == ZatcaDocumentStatus.AcceptedWithWarnings)
            .Select(d => new ZatcaIssueDto(d.SaleInvoiceId, d.Number, FirstCode(d.Messages)))));

        return new ZatcaPhase2SummaryDto(latest?.Status.ToString() ?? "None", device?.CertificateExpiresAt, docs.Count,
            docs.Count(d => d.Status == ZatcaDocumentStatus.Reported), docs.Count(d => d.Status == ZatcaDocumentStatus.Cleared),
            docs.Count(d => d.Status == ZatcaDocumentStatus.AcceptedWithWarnings), pending.Count,
            docs.Count(d => d.Status == ZatcaDocumentStatus.Rejected));
    }

    private static string? FirstCode(string? messages)
    {
        var list = Phase2.ZatcaDocumentService.ParseMessages(messages);
        return (list.FirstOrDefault(m => m.Type == "ERROR") ?? list.FirstOrDefault())?.Code;
    }

    private static List<ZatcaCheckDto> SellerChecks(Company company, Branch branch)
    {
        var name = company.NameAr ?? company.Name;
        return
        [
            Check("sellerVat", ZatcaCheckStatus.Fail, VatNumber().IsMatch(company.VatNumber ?? "") ? [] : [new ZatcaIssueDto(null, null, company.VatNumber)]),
            // The QR code and the invoice carry the seller name in Arabic; the QR field holds at most 255 bytes.
            Check("sellerArabicName", ZatcaCheckStatus.Fail,
                string.IsNullOrWhiteSpace(company.NameAr) || System.Text.Encoding.UTF8.GetByteCount(name) > 255 ? [new ZatcaIssueDto(null, null, company.Name)] : []),
            Check("sellerAddress", ZatcaCheckStatus.Warning,
                string.IsNullOrWhiteSpace(branch.Address ?? company.Address) || string.IsNullOrWhiteSpace(branch.City ?? company.City)
                    ? [new ZatcaIssueDto(null, null, branch.Code)] : []),
            // Standard (B2B) tax invoices show another seller identifier such as the commercial registration.
            Check("sellerCr", ZatcaCheckStatus.Warning, string.IsNullOrWhiteSpace(company.CommercialRegistration) ? [new ZatcaIssueDto(null, null, null)] : []),
        ];
    }

    /// <summary>Numbers run from 1 each year per branch; any number missing between the lowest and highest in the range is a gap.</summary>
    private async Task<ZatcaCheckDto> SequenceCheckAsync(Guid branchId, List<SaleInvoice> invoices, CancellationToken ct)
    {
        var issues = new List<ZatcaIssueDto>();
        foreach (var year in invoices.Select(YearOf).Distinct())
        {
            var inRange = invoices.Where(i => YearOf(i) == year).Select(i => i.Sequence).ToList();
            var (lo, hi) = (inRange.Min(), inRange.Max());
            var prefix = $"-{year}-";
            var present = (await db.SaleInvoices.AsNoTracking()
                .Where(i => i.BranchId == branchId && i.Number.Contains(prefix) && i.Sequence >= lo && i.Sequence <= hi)
                .Select(i => i.Sequence).ToListAsync(ct)).ToHashSet();
            for (var n = lo; n <= hi; n++)
                if (!present.Contains(n)) issues.Add(new ZatcaIssueDto(null, null, $"{year}-{n:000000}"));
        }
        return Check("sequence", ZatcaCheckStatus.Fail, issues);
    }

    /// <summary>
    /// Recomputes each chained invoice's hash and checks it points at the invoice numbered just before it.
    /// Day order and number order can differ (a range picks invoices by business day), so links are checked against
    /// the stored numbering, not against the order the range returns.
    /// </summary>
    private async Task<List<ZatcaCheckDto>> ChainChecksAsync(Guid branchId, List<SaleInvoice> invoices, CancellationToken ct)
    {
        var broken = new List<ZatcaIssueDto>();
        foreach (var group in invoices.Where(i => i.InvoiceHash is not null).GroupBy(YearOf))
        {
            var ordered = group.OrderBy(i => i.Sequence).ToList();
            var (lo, hi) = (ordered[0].Sequence, ordered[^1].Sequence);
            var prefix = $"-{group.Key}-";
            // Hashes of every invoice numbered from just below the range to its top, plus the nearest one below it.
            var known = (await db.SaleInvoices.AsNoTracking()
                    .Where(i => i.BranchId == branchId && i.Number.Contains(prefix) && i.Sequence >= lo && i.Sequence <= hi)
                    .Select(i => new { i.Sequence, i.InvoiceHash }).ToListAsync(ct))
                .ToDictionary(x => x.Sequence, x => x.InvoiceHash);
            var below = await db.SaleInvoices.AsNoTracking()
                .Where(i => i.BranchId == branchId && i.Number.Contains(prefix) && i.Sequence < lo)
                .OrderByDescending(i => i.Sequence).Select(i => new { i.Sequence, i.InvoiceHash }).FirstOrDefaultAsync(ct);
            if (below is not null) known[below.Sequence] = below.InvoiceHash;
            var numbers = known.Keys.Order().ToList();

            foreach (var inv in ordered)
            {
                var idx = numbers.BinarySearch(inv.Sequence);
                // The invoice before it: genesis for the first; null means it was issued before the chain started.
                var expectedPrev = idx > 0 ? known[numbers[idx - 1]] : InvoiceHashChain.Genesis;
                var linkOk = expectedPrev is null || inv.PreviousHash == expectedPrev;
                var hashOk = InvoiceHashChain.Compute(inv, inv.PreviousHash ?? "") == inv.InvoiceHash;
                if (!linkOk || !hashOk) broken.Add(new ZatcaIssueDto(inv.Id, inv.Number, hashOk ? "link" : "content"));
            }
        }
        var unchained = invoices.Where(i => i.InvoiceHash is null).Select(i => new ZatcaIssueDto(i.Id, i.Number, null));
        return [Check("chain", ZatcaCheckStatus.Fail, broken), Check("unchained", ZatcaCheckStatus.Info, unchained)];
    }

    private static ZatcaCheckDto TotalsCheck(List<SaleInvoice> invoices)
    {
        var issues = new List<ZatcaIssueDto>();
        foreach (var i in invoices)
        {
            var lines = i.Lines.ToList();
            var ok = Math.Abs(i.NetTotal + i.VatTotal - i.GrandTotal) <= Tolerance
                     && Math.Abs(lines.Sum(l => l.NetAmount) - i.NetTotal) <= Tolerance
                     && Math.Abs(lines.Sum(l => l.VatAmount) - i.VatTotal) <= Tolerance
                     && lines.All(l => Math.Abs(Vat.Money(l.NetAmount * i.VatRate / 100m) - l.VatAmount) <= Tolerance);
            if (!ok) issues.Add(new ZatcaIssueDto(i.Id, i.Number, i.GrandTotal.ToString("0.00", CultureInfo.InvariantCulture)));
        }
        return Check("totals", ZatcaCheckStatus.Fail, issues);
    }

    private static ZatcaCheckDto Check(string code, ZatcaCheckStatus whenFound, IEnumerable<ZatcaIssueDto> found)
    {
        var all = found.ToList();
        return new ZatcaCheckDto(code, all.Count == 0 ? ZatcaCheckStatus.Pass : whenFound, all.Count, all.Take(MaxExamples).ToList());
    }

    /// <summary>The numbering year, from the invoice number "CODE-YYYY-000123" (branch codes may contain dashes).</summary>
    private static int YearOf(SaleInvoice i)
    {
        var parts = i.Number.Split('-');
        return parts.Length >= 3 && int.TryParse(parts[^2], NumberStyles.None, CultureInfo.InvariantCulture, out var y) ? y : i.BusinessDay.Year;
    }
}
