using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

/// <summary>Company-wide configuration. One row per company.</summary>
public class CompanySettings : AuditableEntity
{
    public Guid CompanyId { get; set; }
    public Company? Company { get; set; }

    /// <summary>VAT percentage, e.g. 15.00.</summary>
    public decimal VatRate { get; set; } = 15m;
    /// <summary>When true, entered prices already include VAT.</summary>
    public bool PricesIncludeVat { get; set; } = true;
    public string Currency { get; set; } = "SAR";
    /// <summary>"ar" or "en".</summary>
    public string DefaultLanguage { get; set; } = "ar";
    public string TimeZone { get; set; } = "Asia/Riyadh";
    /// <summary>Local time when one business day ends and the next begins.</summary>
    public TimeOnly BusinessDayCutoff { get; set; } = new(0, 0);
    public string DateFormat { get; set; } = "dd/MM/yyyy";
    public int MoneyDecimals { get; set; } = 2;
    public int VolumeDecimals { get; set; } = 3;
    /// <summary>Allowed meter error for calibration tests, in percent either way.</summary>
    public decimal CalibrationTolerancePercent { get; set; } = 0.5m;
    /// <summary>Default interval between calibrations.</summary>
    public int CalibrationIntervalDays { get; set; } = 180;
    /// <summary>When true, a sale can only be recorded while the branch has an open shift.</summary>
    public bool RequireOpenShiftForSales { get; set; } = true;
    /// <summary>Cash over/short within this amount is accepted at shift close without a manager note.</summary>
    public decimal CashVarianceTolerance { get; set; } = 5m;
    /// <summary>Wet stock gain or loss within this share of litres sold is normal (evaporation, temperature).</summary>
    public decimal WetStockTolerancePercent { get; set; } = 0.5m;
}
