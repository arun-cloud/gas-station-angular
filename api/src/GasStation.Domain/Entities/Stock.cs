using GasStation.Domain.Common;

namespace GasStation.Domain.Entities;

/// <summary>A physical tank measurement (dip stick or automatic tank gauge) compared with book stock.</summary>
public class TankDip : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Guid TankId { get; set; }
    public Tank? Tank { get; set; }
    public DateTime MeasuredAt { get; set; }
    /// <summary>Fuel volume read from the tank chart or gauge, litres.</summary>
    public decimal MeasuredLitres { get; set; }
    /// <summary>Optional stick height, millimetres, as written on the dip sheet.</summary>
    public decimal? DipHeightMm { get; set; }
    /// <summary>Water found at the bottom, litres. Water above a small amount means a leak or contaminated delivery.</summary>
    public decimal WaterLitres { get; set; }
    /// <summary>Book stock at the moment of the dip.</summary>
    public decimal BookLitres { get; set; }
    /// <summary>True when book stock was reset to the measured value.</summary>
    public bool BookAdjusted { get; set; }
    public string? Note { get; set; }
}

/// <summary>Fuel received into a tank from a tanker.</summary>
public class FuelDelivery : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public Guid TankId { get; set; }
    public Tank? Tank { get; set; }
    public DateTime DeliveredAt { get; set; }
    /// <summary>Delivery note / bill of lading number from the supplier.</summary>
    public required string DeliveryNoteNumber { get; set; }
    /// <summary>Litres on the delivery note.</summary>
    public decimal NoteLitres { get; set; }
    /// <summary>Litres actually received (dip after − dip before, or meter).</summary>
    public decimal ReceivedLitres { get; set; }
    public string? TruckPlate { get; set; }
    public string? DriverName { get; set; }
    /// <summary>Set in Phase 6 when the delivery is matched to a supplier and purchase order.</summary>
    public Guid? SupplierId { get; set; }
    public Guid? PurchaseOrderId { get; set; }
    /// <summary>Cost per litre before VAT, when known.</summary>
    public decimal? UnitCost { get; set; }
    public string? Note { get; set; }
}

/// <summary>A reconciled and locked business day for a branch.</summary>
public class DayClose : AuditableEntity, IBranchScoped
{
    public Guid BranchId { get; set; }
    public DateOnly BusinessDay { get; set; }
    public DateTime ClosedAt { get; set; }
    public Guid ClosedBy { get; set; }
    public int InvoiceCount { get; set; }
    public decimal SalesTotal { get; set; }
    public decimal SalesLitres { get; set; }
    public decimal MeterLitres { get; set; }
    public decimal CashVariance { get; set; }
    public string? Notes { get; set; }
}
