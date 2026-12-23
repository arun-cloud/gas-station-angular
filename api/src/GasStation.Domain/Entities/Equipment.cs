using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

/// <summary>A fuel grade the company sells, e.g. Gasoline 91. Shared by every branch.</summary>
public class FuelProduct : AuditableEntity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? NameAr { get; set; }
    /// <summary>Colour used on nozzle handles and screens, e.g. "#2E7D32".</summary>
    public required string ColorHex { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>An underground storage tank at a branch.</summary>
public class Tank : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }
    public int Number { get; set; }
    public Guid FuelProductId { get; set; }
    public FuelProduct? FuelProduct { get; set; }
    /// <summary>Litres.</summary>
    public decimal Capacity { get; set; }
    /// <summary>Litres. Alert when book stock falls below this.</summary>
    public decimal MinLevel { get; set; }
    /// <summary>Book stock in litres: opening level + deliveries - sales, corrected by dips.</summary>
    public decimal CurrentLevel { get; set; }
    /// <summary>Litres sold a day before the app was used. Fills in for missing days until there is a week of sales.</summary>
    public decimal? StartingDailyLitres { get; set; }
    public bool IsActive { get; set; } = true;
}

public enum DispenserStatus
{
    Idle = 0,
    InUse = 1,
    Maintenance = 2,
    Offline = 3,
}

/// <summary>A pump island unit with one or more nozzles.</summary>
public class Dispenser : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }
    public int Number { get; set; }
    public string? Model { get; set; }
    public string? SerialNumber { get; set; }
    public DispenserStatus Status { get; set; } = DispenserStatus.Idle;
    public bool IsActive { get; set; } = true;
    public ICollection<Nozzle> Nozzles { get; set; } = new List<Nozzle>();
}

/// <summary>A hose on a dispenser. It draws from one tank, so its fuel is the tank's fuel.</summary>
public class Nozzle : AuditableEntity
{
    public Guid DispenserId { get; set; }
    public Dispenser? Dispenser { get; set; }
    public int Number { get; set; }
    public Guid TankId { get; set; }
    public Tank? Tank { get; set; }
    /// <summary>Latest electronic totaliser reading in litres. Updated by shift readings.</summary>
    public decimal TotalizerReading { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>A pump price for a fuel at a branch, valid from EffectiveFrom until the next price.</summary>
public class FuelPrice : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }
    public Guid FuelProductId { get; set; }
    public FuelProduct? FuelProduct { get; set; }
    /// <summary>Price per litre in the company currency, as entered (VAT inclusive or not per settings).</summary>
    public decimal PricePerLitre { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public string? Note { get; set; }
}

public enum CalibrationResult
{
    Pass = 0,
    Fail = 1,
}

/// <summary>A meter accuracy test on a nozzle, e.g. dispensing 20 L into a certified can.</summary>
public class CalibrationRecord : AuditableEntity
{
    public Guid NozzleId { get; set; }
    public Nozzle? Nozzle { get; set; }
    public DateTime CalibratedAt { get; set; }
    /// <summary>Litres the meter showed.</summary>
    public decimal MeterVolume { get; set; }
    /// <summary>Litres actually measured in the test can.</summary>
    public decimal MeasuredVolume { get; set; }
    /// <summary>(Meter - Measured) / Measured * 100.</summary>
    public decimal VariancePercent { get; set; }
    public decimal TolerancePercent { get; set; }
    public CalibrationResult Result { get; set; }
    public string? PerformedBy { get; set; }
    public string? CertificateNumber { get; set; }
    public DateOnly? NextDueOn { get; set; }
    public string? Notes { get; set; }
}
