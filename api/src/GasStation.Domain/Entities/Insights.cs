namespace GasStation.Domain.Entities;

/// <summary>One recorded change or security event. Written by the save interceptor and the sign-in flow; never edited.</summary>
public class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime OccurredAt { get; set; }
    public Guid? UserId { get; set; }
    /// <summary>Created, Updated, Deleted, SignedIn or SignInFailed.</summary>
    public required string Action { get; set; }
    public required string EntityType { get; set; }
    public required string EntityId { get; set; }
    public Guid? BranchId { get; set; }
    /// <summary>JSON object of changed properties: { "Name": { "old": "A", "new": "B" } }.</summary>
    public string? Changes { get; set; }
}

public enum NotificationKind
{
    LowTank = 0,
    CashVariance = 1,
    WetStockVariance = 2,
    OverdueBill = 3,
    CalibrationDue = 4,
    PumpFault = 5,
    ZatcaIssue = 6,
}

public enum NotificationSeverity
{
    Info = 0,
    Warning = 1,
    Critical = 2,
}

/// <summary>A condition someone should act on. Raised and resolved by the notification scan; text is built in the UI from Kind and Params.</summary>
public class Notification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BranchId { get; set; }
    public NotificationKind Kind { get; set; }
    public NotificationSeverity Severity { get; set; }
    /// <summary>Stable identity of the condition, e.g. "low-tank:{tankId}", so a scan never raises it twice.</summary>
    public required string Key { get; set; }
    /// <summary>JSON values for the message, e.g. {"tank":2,"litres":3987}.</summary>
    public required string Params { get; set; }
    /// <summary>App path to open, e.g. "/stock".</summary>
    public required string Link { get; set; }
    public DateTime RaisedAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
}

public class NotificationRead
{
    public Guid NotificationId { get; set; }
    public Guid UserId { get; set; }
    public DateTime ReadAt { get; set; }
}
