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
public sealed partial class ZatcaMonitorService(IAppDbContext db, IBranchAccessService access, IOptions<ZatcaOptions> options)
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

        return new ZatcaComplianceDto(q.From, q.To, invoices.Count,
            invoices.Count(i => i.Kind == InvoiceKind.Simplified), invoices.Count(i => i.Kind == InvoiceKind.Standard),
            invoices.Count(i => i.Status == InvoiceStatus.Voided), invoices.Count(i => i.InvoiceHash is not null),
            seller, checks, options.Value.Phase2Enabled, options.Value.Environment);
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
