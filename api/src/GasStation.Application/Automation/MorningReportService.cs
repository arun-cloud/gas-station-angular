using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GasStation.Application.Automation;

/// <summary>The morning report: its settings per branch, the PDF, and sending what is due.</summary>
public sealed class MorningReportService(
    IAppDbContext db, IBranchAccessService access, IDailySummaryService summaries, ISummaryRenderer renderer, IEmailSender email,
    TimeProvider clock, ILogger<MorningReportService> logger) : IMorningReportService
{
    /// <summary>Wait after a failed try.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(15);

    public async Task<BranchAutomationDto> GetAsync(Guid branchId, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        return await MapAsync(branchId, ct);
    }

    public async Task<BranchAutomationDto> SaveAsync(SaveBranchAutomationRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        if (!await db.Branches.AnyAsync(b => b.Id == r.BranchId, ct)) throw new NotFoundException("Branch", r.BranchId);
        var a = await db.BranchAutomations.FirstOrDefaultAsync(x => x.BranchId == r.BranchId, ct);
        if (a is null) db.BranchAutomations.Add(a = new BranchAutomation { BranchId = r.BranchId });

        var turnedOn = r.EmailEnabled && !a.EmailEnabled;
        a.EmailEnabled = r.EmailEnabled;
        a.SendAt = TimeOnly.ParseExact(r.SendAt, "HH:mm");
        a.Recipients = string.Join(',', r.Recipients.Distinct(StringComparer.OrdinalIgnoreCase));
        a.Language = r.Language;
        a.MonthTarget = r.MonthTarget is { } t ? Vat.Money(t) : null;
        a.ReorderDays = decimal.Round(r.ReorderDays, 1);
        a.CoverDays = decimal.Round(r.CoverDays, 1);
        a.MaxLoadLitres = Vat.Litres(r.MaxLoadLitres);
        a.RoundToLitres = Vat.Litres(r.RoundToLitres);
        if (turnedOn)
        {
            // Turned on after today's sending time: the first email comes tomorrow, not at once.
            var (time, reportDay) = await NowAsync(ct);
            a.LastError = null;
            a.LastAttemptAt = null;
            if (time >= a.SendAt) a.LastReportDay = reportDay;
        }

        if (r.Tanks is { Count: > 0 })
        {
            var tanks = await db.Tanks.Where(x => x.BranchId == r.BranchId).ToDictionaryAsync(x => x.Id, ct);
            foreach (var x in r.Tanks)
            {
                if (!tanks.TryGetValue(x.TankId, out var tank)) throw new NotFoundException("Tank", x.TankId);
                tank.StartingDailyLitres = x.StartingDailyLitres is > 0 and var litres ? Vat.Litres(litres) : null;
            }
        }
        await db.SaveChangesAsync(ct);
        return await MapAsync(r.BranchId, ct);
    }

    public async Task SendTestAsync(Guid branchId, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        if (!email.IsConfigured) throw new BusinessRuleException("No email account is connected yet. Set the mail server on the API first.");
        var a = await db.BranchAutomations.AsNoTracking().FirstOrDefaultAsync(x => x.BranchId == branchId, ct);
        if (a is null || a.Recipients.Length == 0) throw new BusinessRuleException("Save at least one email address first.");
        var (_, day) = await NowAsync(ct);
        try { await SendAsync(a, day, test: true, ct); }
        catch (EmailFailedException ex)
        {
            logger.LogWarning(ex, "Test report email failed for branch {BranchId}", branchId);
            throw new BusinessRuleException(ex.Message);
        }
    }

    public async Task<ReportFile> PdfAsync(Guid branchId, DateOnly day, string language, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var summary = await summaries.BuildAsync(branchId, day, ct);
        return new ReportFile(renderer.Pdf(summary, language == "en" ? "en" : "ar"), FileName(summary));
    }

    public async Task<int> SendDueAsync(CancellationToken ct = default)
    {
        if (!email.IsConfigured) return 0;
        var (time, day) = await NowAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var due = (await db.BranchAutomations.AsNoTracking().Where(a => a.EmailEnabled && a.Recipients != "" && a.Branch!.IsActive).ToListAsync(ct))
            .Where(a => time >= a.SendAt && (a.LastReportDay is null || a.LastReportDay < day) && (a.LastAttemptAt is null || now - a.LastAttemptAt >= RetryAfter)).ToList();
        var sent = 0;
        foreach (var a in due)
        {
            // Claim the try first: only one server gets the row, and a crash halfway can't send in a loop.
            var claimed = await db.BranchAutomations
                .Where(x => x.Id == a.Id && x.LastAttemptAt == a.LastAttemptAt && x.LastReportDay == a.LastReportDay)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastAttemptAt, now), ct);
            if (claimed == 0) continue;
            try
            {
                await SendAsync(a, day, test: false, ct);
                await db.BranchAutomations.Where(x => x.Id == a.Id).ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.LastReportDay, day).SetProperty(x => x.LastSentAt, now).SetProperty(x => x.LastError, (string?)null), CancellationToken.None);
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Morning report failed for branch {BranchId}", a.BranchId);
                var error = ex is EmailFailedException ? ex.Message : "The report could not be made. See the API log.";
                error = error.Length > 300 ? error[..300] : error;
                await db.BranchAutomations.Where(x => x.Id == a.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastError, error), ct);
            }
        }
        return sent;
    }

    private async Task SendAsync(BranchAutomation a, DateOnly day, bool test, CancellationToken ct)
    {
        var summary = await summaries.BuildAsync(a.BranchId, day, ct);
        var content = renderer.Email(summary, a.Language, email.AppUrl);
        var subject = test ? (a.Language == "ar" ? "تجربة: " : "Test: ") + content.Subject : content.Subject;
        await email.SendAsync(new EmailMessage(a.Recipients.Split(','), subject, content.Html, content.Text,
            [new EmailAttachment(FileName(summary), "application/pdf", renderer.Pdf(summary, a.Language))]), ct);
    }

    /// <summary>Company-local time now, and the last finished business day.</summary>
    private async Task<(TimeOnly Time, DateOnly ReportDay)> NowAsync(CancellationToken ct)
    {
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var local = TimeZoneInfo.ConvertTimeFromUtc(now, TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone));
        return (TimeOnly.FromDateTime(local), BusinessDay.Of(now, settings.TimeZone, settings.BusinessDayCutoff).AddDays(-1));
    }

    private static string FileName(DailySummary s) => $"daily-summary-{s.Day:yyyy-MM-dd}.pdf";

    private async Task<BranchAutomationDto> MapAsync(Guid branchId, CancellationToken ct)
    {
        var a = await db.BranchAutomations.AsNoTracking().FirstOrDefaultAsync(x => x.BranchId == branchId, ct) ?? new BranchAutomation { BranchId = branchId };
        var tanks = await db.Tanks.AsNoTracking().Include(t => t.FuelProduct).Where(t => t.BranchId == branchId && t.IsActive).OrderBy(t => t.Number)
            .Select(t => new TankStartDto(t.Id, t.Number, t.FuelProduct!.Name, t.FuelProduct.NameAr, t.StartingDailyLitres)).ToListAsync(ct);
        return new BranchAutomationDto(branchId, a.EmailEnabled, a.SendAt.ToString("HH:mm"), a.Recipients.Split(',', StringSplitOptions.RemoveEmptyEntries), a.Language,
            a.MonthTarget, a.ReorderDays, a.CoverDays, a.MaxLoadLitres, a.RoundToLitres, tanks, email.IsConfigured, a.LastReportDay, a.LastSentAt, a.LastError);
    }
}
