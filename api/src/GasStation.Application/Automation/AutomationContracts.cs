using System.Net.Mail;
using FluentValidation;
using GasStation.Application.Common;

namespace GasStation.Application.Automation;

/// <summary>What to order for one fuel. Litres are 0 when there is nothing to order or not enough sales to tell.</summary>
public sealed record FuelOrderDto(
    Guid FuelProductId, string FuelCode, string FuelName, string? FuelNameAr, string ColorHex, decimal Level, decimal Capacity, decimal MinLevel,
    decimal PerDay, bool RoughPace, decimal? DaysLeft, decimal OnOrder, FuelOrderAction Action, decimal Litres, DateOnly OrderOn, decimal? CoversDays);

/// <param name="StockAsOf">Shift-totals branches book sales at shift close, so stock is only right as of the last close.</param>
public sealed record FuelOrderPlanDto(
    DateOnly Today, bool ShiftTotals, DateTime? StockAsOf, decimal ReorderDays, decimal CoverDays, IReadOnlyList<FuelOrderDto> Fuels);

public sealed record TankStartDto(Guid TankId, int TankNumber, string FuelName, string? FuelNameAr, decimal? StartingDailyLitres);

public sealed record BranchAutomationDto(
    Guid BranchId, bool EmailEnabled, string SendAt, IReadOnlyList<string> Recipients, string Language, decimal? MonthTarget,
    decimal ReorderDays, decimal CoverDays, decimal MaxLoadLitres, decimal RoundToLitres, IReadOnlyList<TankStartDto> Tanks,
    bool EmailReady, DateOnly? LastReportDay, DateTime? LastSentAt, string? LastError);

public sealed record TankStartRequest(Guid TankId, decimal? StartingDailyLitres);

public sealed record SaveBranchAutomationRequest(
    Guid BranchId, bool EmailEnabled, string SendAt, IReadOnlyList<string> Recipients, string Language, decimal? MonthTarget,
    decimal ReorderDays, decimal CoverDays, decimal MaxLoadLitres, decimal RoundToLitres, IReadOnlyList<TankStartRequest>? Tanks = null);

public interface IFuelOrderService
{
    /// <summary>What to order today for each fuel of the branch.</summary>
    Task<FuelOrderPlanDto> PlanAsync(Guid branchId, CancellationToken ct = default);
    /// <summary>The same plan without the access check, for background jobs and callers that already checked.</summary>
    Task<FuelOrderPlanDto> BuildAsync(Guid branchId, CancellationToken ct = default);
}

public interface IDailySummaryService
{
    /// <summary>No access check: callers check, or are background jobs.</summary>
    Task<DailySummary> BuildAsync(Guid branchId, DateOnly day, CancellationToken ct = default);
}

public sealed record ReportFile(byte[] Content, string FileName);

public interface IMorningReportService
{
    Task<BranchAutomationDto> GetAsync(Guid branchId, CancellationToken ct = default);
    Task<BranchAutomationDto> SaveAsync(SaveBranchAutomationRequest request, CancellationToken ct = default);
    /// <summary>Sends the report of the last finished day to the saved addresses now, marked as a test.</summary>
    Task SendTestAsync(Guid branchId, CancellationToken ct = default);
    /// <summary>The daily performance summary as a PDF.</summary>
    Task<ReportFile> PdfAsync(Guid branchId, DateOnly day, string language, CancellationToken ct = default);
    /// <summary>Sends every report that is due. Returns how many went out.</summary>
    Task<int> SendDueAsync(CancellationToken ct = default);
}

public sealed record EmailAttachment(string FileName, string ContentType, byte[] Content);
public sealed record EmailMessage(IReadOnlyList<string> To, string Subject, string Html, string Text, IReadOnlyList<EmailAttachment> Attachments);

/// <summary>The mail server refused the message or can't be reached. The message is safe to show and never holds the password.</summary>
public sealed class EmailFailedException(string message, Exception? inner = null) : Exception(message, inner);

public interface IEmailSender
{
    /// <summary>False until a mail server and a sender address are configured.</summary>
    bool IsConfigured { get; }
    /// <summary>Web address of the app for links in emails, without a trailing slash; null when not configured.</summary>
    string? AppUrl { get; }
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

public sealed record EmailContent(string Subject, string Html, string Text);

/// <summary>Turns a summary into the email and the PDF, in Arabic or English.</summary>
public interface ISummaryRenderer
{
    EmailContent Email(DailySummary summary, string language, string? appUrl);
    byte[] Pdf(DailySummary summary, string language);
}

public sealed class SaveBranchAutomationRequestValidator : AbstractValidator<SaveBranchAutomationRequest>
{
    public const int MaxRecipients = 10;

    public SaveBranchAutomationRequestValidator()
    {
        RuleFor(x => x.BranchId).NotEmpty();
        RuleFor(x => x.SendAt).Must(v => TimeOnly.TryParseExact(v, "HH:mm", out _)).WithMessage("The time must be in HH:mm format.");
        RuleFor(x => x.Language).Must(l => l is "ar" or "en").WithMessage("Language must be 'ar' or 'en'.");
        RuleFor(x => x.Recipients).NotNull().Must(r => r is null || r.All(IsAddress)).WithMessage("One of the email addresses is not valid.")
            .Must(r => r is null || r.Count <= MaxRecipients).WithMessage($"Use at most {MaxRecipients} addresses.")
            .Must(r => r is null || r.Sum(a => (a ?? "").Length + 1) <= 1000).WithMessage("The addresses are too long.");
        RuleFor(x => x.Recipients).Must(r => r is { Count: > 0 }).When(x => x.EmailEnabled).WithMessage("Add at least one email address.");
        RuleFor(x => x.MonthTarget).GreaterThan(0m).LessThan(1_000_000_000m).When(x => x.MonthTarget is not null);
        RuleFor(x => x.ReorderDays).InclusiveBetween(0.5m, 30m);
        RuleFor(x => x.CoverDays).InclusiveBetween(1m, 60m)
            .GreaterThan(x => x.ReorderDays).WithMessage("An order must cover more days than the days left when you order.");
        RuleFor(x => x.MaxLoadLitres).InclusiveBetween(100m, 200_000m)
            .GreaterThanOrEqualTo(x => x.RoundToLitres).WithMessage("The largest load can't be smaller than the rounding.");
        RuleFor(x => x.RoundToLitres).InclusiveBetween(1m, 50_000m);
        RuleForEach(x => x.Tanks).Must(t => t.StartingDailyLitres is null or (>= 0m and < 1_000_000m)).WithMessage("Daily sales can't be negative.");
    }

    /// <summary>A plain address with no display name and nothing that could add another header or recipient.</summary>
    internal static bool IsAddress(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 256 && value.IndexOfAny([',', ';', '<', '>', '"', '\r', '\n', ' ']) < 0
        && MailAddress.TryCreate(value, out var a) && a.Address == value && a.Host.Contains('.');
}
