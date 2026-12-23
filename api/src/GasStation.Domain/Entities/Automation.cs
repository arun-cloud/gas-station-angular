using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

/// <summary>What the app does by itself for a branch: the morning report email and the fuel order rules. One row per branch.</summary>
public class BranchAutomation : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }

    public bool EmailEnabled { get; set; }
    /// <summary>Local time (company time zone) from which the report of the last finished business day is sent.</summary>
    public TimeOnly SendAt { get; set; } = new(7, 0);
    /// <summary>Email addresses, separated by commas.</summary>
    public string Recipients { get; set; } = "";
    /// <summary>"ar" or "en".</summary>
    public string Language { get; set; } = "ar";
    /// <summary>Sales the branch aims for in a calendar month, VAT included.</summary>
    public decimal? MonthTarget { get; set; }

    /// <summary>Business day of the last report sent, so each day goes out once.</summary>
    public DateOnly? LastReportDay { get; set; }
    public DateTime? LastSentAt { get; set; }
    /// <summary>Set before each try. Two servers can't send the same report, and a failed one waits before the next try.</summary>
    public DateTime? LastAttemptAt { get; set; }
    public string? LastError { get; set; }

    /// <summary>Order when the fuel left lasts less than this many days.</summary>
    public decimal ReorderDays { get; set; } = 2m;
    /// <summary>An order brings the stock up to this many days of sales.</summary>
    public decimal CoverDays { get; set; } = 4m;
    /// <summary>Litres one order can have at most (one tanker).</summary>
    public decimal MaxLoadLitres { get; set; } = 20000m;
    /// <summary>Order quantities are rounded up to a multiple of this.</summary>
    public decimal RoundToLitres { get; set; } = 1000m;
}
