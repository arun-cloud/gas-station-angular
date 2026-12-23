using GasStation.Application.Purchasing;
using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Sales;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Stock;

/// <summary>Tank dips and fuel deliveries: the physical side of wet stock.</summary>
public sealed class StockService(
    IAppDbContext db, IBranchAccessService access, ICurrentUser user, IUserDirectory users, ISupplierNames suppliers,
    TimeProvider clock) : IStockService
{
    /// <summary>Sales history used for the days-left forecast.</summary>
    public const int OutlookWindowDays = 28;
    /// <summary>Fewer days of sales than this and the forecast is shown as a rough guide only.</summary>
    public const int OutlookMinimumDays = 7;

    public async Task<IReadOnlyList<TankOutlookDto>> OutlookAsync(Guid branchId, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var since = now.AddDays(-OutlookWindowDays);
        var tanks = await db.Tanks.AsNoTracking().Where(t => t.BranchId == branchId && t.IsActive).OrderBy(t => t.Number).ToListAsync(ct);
        var tankIds = tanks.Select(t => t.Id).ToList();
        var sales = await (
            from l in db.SaleInvoiceLines.AsNoTracking()
            join i in db.SaleInvoices.AsNoTracking() on l.InvoiceId equals i.Id
            where tankIds.Contains(l.TankId) && i.Status == InvoiceStatus.Completed && i.IssuedAt >= since
            select new { l.TankId, l.Quantity, i.IssuedAt }).ToListAsync(ct);
        sales.AddRange((await db.MeterSales.AsNoTracking().Where(m => tankIds.Contains(m.TankId) && m.SoldAt >= since).ToListAsync(ct))
            .Select(m => new { m.TankId, m.Quantity, IssuedAt = m.SoldAt }));
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var today = BusinessDay.Of(now, settings.TimeZone, settings.BusinessDayCutoff);

        return tanks.Select(t =>
        {
            var mine = sales.Where(s => s.TankId == t.Id).ToList();
            if (mine.Count == 0) return new TankOutlookDto(t.Id, t.Number, t.CurrentLevel, t.MinLevel, 0, 0, false, null, null, null);
            // Average over the days since the first sale in the window, so a new tank is not diluted by empty days.
            var first = mine.Min(s => s.IssuedAt);
            var days = Math.Max(1, (int)Math.Ceiling((now - first).TotalDays));
            var perDay = decimal.Round(mine.Sum(s => s.Quantity) / days, 1);
            decimal? toReorder = perDay > 0 ? decimal.Round(Math.Max(0, t.CurrentLevel - t.MinLevel) / perDay, 1) : null;
            decimal? toEmpty = perDay > 0 ? decimal.Round(Math.Max(0, t.CurrentLevel) / perDay, 1) : null;
            DateOnly? reorderBy = toReorder is { } d ? today.AddDays((int)Math.Floor(d)) : null;
            return new TankOutlookDto(t.Id, t.Number, t.CurrentLevel, t.MinLevel, perDay, days, days >= OutlookMinimumDays, toReorder, toEmpty, reorderBy);
        }).ToList();
    }

    public async Task<PagedResult<TankDipDto>> ListDipsAsync(StockQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var (from, to) = await WindowAsync(q, ct);
        var query = db.TankDips.AsNoTracking().Include(d => d.Tank).ThenInclude(t => t!.FuelProduct).Where(d => d.BranchId == q.BranchId);
        if (q.TankId is not null) query = query.Where(d => d.TankId == q.TankId);
        if (from is not null) query = query.Where(d => d.MeasuredAt >= from);
        if (to is not null) query = query.Where(d => d.MeasuredAt < to);
        var total = await query.CountAsync(ct);
        var page = await query.OrderByDescending(d => d.MeasuredAt).Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var names = await users.GetNamesAsync(page.Where(d => d.CreatedBy is not null).Select(d => d.CreatedBy!.Value), ct);
        return new PagedResult<TankDipDto>(page.Select(d => Map(d, names)).ToList(), q.SafePage, q.SafePageSize, total);
    }

    public async Task<TankDipDto> RecordDipAsync(RecordDipRequest r, CancellationToken ct = default)
    {
        var tank = await db.Tanks.Include(t => t.FuelProduct).FirstOrDefaultAsync(t => t.Id == r.TankId, ct)
            ?? throw new NotFoundException("Tank", r.TankId);
        await access.EnsureAccessAsync(tank.BranchId, ct);
        if (r.AdjustBook && !(user.Role is Domain.Enums.UserRole.Manager or Domain.Enums.UserRole.Admin))
            throw new ForbiddenException("Only a manager can reset book stock to a dip.");
        if (r.MeasuredLitres > tank.Capacity)
            throw new BusinessRuleException($"The tank holds at most {tank.Capacity:0} litres. Check the reading.");

        var now = clock.GetUtcNow().UtcDateTime;
        var at = r.MeasuredAt?.ToUniversalTime() ?? now;
        if (at > now.AddMinutes(5)) throw new BusinessRuleException("A dip cannot be dated in the future.");

        // With shift totals, sales leave the book only when the shift closes, so a dip inside a shift has nothing right to compare with.
        var totalsBranch = await UsesShiftTotalsAsync(tank.BranchId, ct);
        if (await db.Shifts.AnyAsync(s => s.BranchId == tank.BranchId && s.OpenedAt < at
                && ((s.Status == ShiftStatus.Open && totalsBranch) || (s.CardTotal != null && s.ClosedAt > at)), ct))
            throw new BusinessRuleException("Dip the tanks between two shifts: after closing one and before opening the next.");

        // Book stock at the dip moment: current book minus sales and deliveries booked since then.
        var book = tank.CurrentLevel;
        if (at < now.AddMinutes(-1))
        {
            var soldSince = (await db.SaleInvoiceLines.AsNoTracking()
                .Where(l => l.TankId == tank.Id && db.SaleInvoices.Any(i => i.Id == l.InvoiceId && i.Status == InvoiceStatus.Completed && i.IssuedAt > at))
                .Select(l => l.Quantity).ToListAsync(ct)).Sum();
            soldSince += (await db.MeterSales.AsNoTracking().Where(m => m.TankId == tank.Id && m.SoldAt > at).Select(m => m.Quantity).ToListAsync(ct)).Sum();
            var receivedSince = (await db.FuelDeliveries.AsNoTracking()
                .Where(d => d.TankId == tank.Id && d.DeliveredAt > at).Select(d => d.ReceivedLitres).ToListAsync(ct)).Sum();
            book = book + soldSince - receivedSince;
        }

        var dip = new TankDip
        {
            BranchId = tank.BranchId, TankId = tank.Id, MeasuredAt = at, MeasuredLitres = Vat.Litres(r.MeasuredLitres),
            DipHeightMm = r.DipHeightMm, WaterLitres = Vat.Litres(r.WaterLitres), BookLitres = Vat.Litres(book),
            BookAdjusted = r.AdjustBook, Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(), Tank = tank,
        };
        if (r.AdjustBook) tank.CurrentLevel += dip.MeasuredLitres - dip.BookLitres;
        db.TankDips.Add(dip);
        await db.SaveChangesAsync(ct);
        return Map(dip, await users.GetNamesAsync(dip.CreatedBy is { } by ? [by] : [], ct));
    }

    public async Task<PagedResult<FuelDeliveryDto>> ListDeliveriesAsync(StockQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var (from, to) = await WindowAsync(q, ct);
        var query = db.FuelDeliveries.AsNoTracking().Include(d => d.Tank).ThenInclude(t => t!.FuelProduct).Where(d => d.BranchId == q.BranchId);
        if (q.TankId is not null) query = query.Where(d => d.TankId == q.TankId);
        if (from is not null) query = query.Where(d => d.DeliveredAt >= from);
        if (to is not null) query = query.Where(d => d.DeliveredAt < to);
        var total = await query.CountAsync(ct);
        var page = await query.OrderByDescending(d => d.DeliveredAt).Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var names = await users.GetNamesAsync(page.Where(d => d.CreatedBy is not null).Select(d => d.CreatedBy!.Value), ct);
        var supplierNames = await suppliers.GetAsync(page.Where(d => d.SupplierId is not null).Select(d => d.SupplierId!.Value), ct);
        return new PagedResult<FuelDeliveryDto>(page.Select(d => Map(d, names, supplierNames)).ToList(), q.SafePage, q.SafePageSize, total);
    }

    public async Task<FuelDeliveryDto> ReceiveDeliveryAsync(ReceiveDeliveryRequest r, CancellationToken ct = default)
    {
        var tank = await db.Tanks.Include(t => t.FuelProduct).FirstOrDefaultAsync(t => t.Id == r.TankId, ct)
            ?? throw new NotFoundException("Tank", r.TankId);
        await access.EnsureAccessAsync(tank.BranchId, ct);
        if (!tank.IsActive) throw new BusinessRuleException("This tank is inactive.");
        var received = Vat.Litres(r.ReceivedLitres);
        // During a shift-totals shift the book still counts fuel already sold, so the check would refuse real deliveries.
        var bookLags = await UsesShiftTotalsAsync(tank.BranchId, ct)
            && await db.Shifts.AnyAsync(s => s.BranchId == tank.BranchId && s.Status == ShiftStatus.Open, ct);
        if (received > tank.Capacity * 1.02m || (!bookLags && tank.CurrentLevel + received > tank.Capacity * 1.02m))
            throw new BusinessRuleException($"Book stock would reach {tank.CurrentLevel + received:0} litres, above the tank's {tank.Capacity:0}. Record a dip first if book stock is wrong.");
        var note = r.DeliveryNoteNumber.Trim();
        if (await db.FuelDeliveries.AnyAsync(d => d.BranchId == tank.BranchId && d.DeliveryNoteNumber == note, ct))
            throw new ConflictException("This delivery note is already recorded at this branch.");

        var now = clock.GetUtcNow().UtcDateTime;
        var at = r.DeliveredAt?.ToUniversalTime() ?? now;
        if (at > now.AddMinutes(5)) throw new BusinessRuleException("A delivery cannot be dated in the future.");

        var supplierId = r.SupplierId;
        var unitCost = r.UnitCost;
        if (r.PurchaseOrderId is { } poId)
        {
            var po = await db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == poId, ct)
                ?? throw new NotFoundException("Purchase order", poId);
            if (po.BranchId != tank.BranchId) throw new BusinessRuleException("The purchase order is for another branch.");
            if (!PurchaseOrderRules.CanReceive(po)) throw new BusinessRuleException("This purchase order is closed or cancelled.");
            if (supplierId is not null && supplierId != po.SupplierId)
                throw new BusinessRuleException("The supplier does not match the purchase order.");
            var line = po.Lines.FirstOrDefault(l => l.FuelProductId == tank.FuelProductId)
                ?? throw new BusinessRuleException("The purchase order has no line for this tank's fuel.");
            supplierId = po.SupplierId;
            unitCost ??= line.UnitCost;
            line.ReceivedLitres += received;
            PurchaseOrderRules.Refresh(po);
        }
        else if (supplierId is { } sid)
        {
            var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid, ct)
                ?? throw new NotFoundException("Supplier", sid);
            if (!supplier.IsActive) throw new BusinessRuleException("This supplier is inactive.");
        }

        var d = new FuelDelivery
        {
            BranchId = tank.BranchId, TankId = tank.Id, DeliveredAt = at, DeliveryNoteNumber = note,
            NoteLitres = Vat.Litres(r.NoteLitres), ReceivedLitres = received,
            TruckPlate = Trim(r.TruckPlate), DriverName = Trim(r.DriverName), UnitCost = unitCost, Note = Trim(r.Note), Tank = tank,
            SupplierId = supplierId, PurchaseOrderId = r.PurchaseOrderId,
        };
        tank.CurrentLevel += received;
        db.FuelDeliveries.Add(d);
        await db.SaveChangesAsync(ct);
        var supplierNames = await suppliers.GetAsync(supplierId is { } id ? [id] : [], ct);
        return Map(d, await users.GetNamesAsync(d.CreatedBy is { } by ? [by] : [], ct), supplierNames);
    }

    private Task<bool> UsesShiftTotalsAsync(Guid branchId, CancellationToken ct) =>
        db.Branches.AsNoTracking().AnyAsync(b => b.Id == branchId && b.SalesEntry == SalesEntryMode.ShiftTotals, ct);

    private async Task<(DateTime? From, DateTime? To)> WindowAsync(StockQuery q, CancellationToken ct)
    {
        if (q.From is null && q.To is null) return (null, null);
        var s = await BusinessDay.LoadSettingsAsync(db, ct);
        DateTime? from = q.From is { } f ? BusinessDay.Window(f, s.TimeZone, s.BusinessDayCutoff).StartUtc : null;
        DateTime? to = q.To is { } t ? BusinessDay.Window(t, s.TimeZone, s.BusinessDayCutoff).EndUtc : null;
        return (from, to);
    }

    private static TankDipDto Map(TankDip d, IReadOnlyDictionary<Guid, string> names) => new(
        d.Id, d.TankId, d.Tank!.Number, d.Tank.FuelProduct!.ToDto(), d.MeasuredAt, d.MeasuredLitres, d.DipHeightMm, d.WaterLitres,
        d.BookLitres, d.MeasuredLitres - d.BookLitres, d.BookAdjusted, d.Note, d.CreatedBy is { } by ? names.GetValueOrDefault(by, "—") : "—");

    private static FuelDeliveryDto Map(FuelDelivery d, IReadOnlyDictionary<Guid, string> names, IReadOnlyDictionary<Guid, string> supplierNames) => new(
        d.Id, d.TankId, d.Tank!.Number, d.Tank.FuelProduct!.ToDto(), d.DeliveredAt, d.DeliveryNoteNumber, d.NoteLitres, d.ReceivedLitres,
        d.NoteLitres - d.ReceivedLitres, d.TruckPlate, d.DriverName, d.SupplierId,
        d.SupplierId is { } sid ? supplierNames.GetValueOrDefault(sid) : null, d.PurchaseOrderId, d.UnitCost, d.Note,
        d.CreatedBy is { } by ? names.GetValueOrDefault(by, "—") : "—");

    private static string? Trim(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
