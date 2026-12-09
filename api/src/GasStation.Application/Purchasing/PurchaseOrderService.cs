using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Sales;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Purchasing;

/// <summary>Fuel orders per branch. Deliveries fill the lines (see StockService); a manager can cancel or close short.</summary>
public sealed class PurchaseOrderService(IAppDbContext db, IBranchAccessService access, IUserDirectory users, TimeProvider clock)
    : IPurchaseOrderService
{
    private const int MaxNumberAttempts = 5;

    public async Task<PagedResult<PurchaseOrderListItemDto>> ListAsync(PurchaseOrderQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var query = db.PurchaseOrders.AsNoTracking().Where(p => p.BranchId == q.BranchId);
        if (q.SupplierId is { } sid) query = query.Where(p => p.SupplierId == sid);
        if (q.Status is { } st) query = query.Where(p => p.Status == st);
        if (q.Receivable == true)
            query = query.Where(p => p.Status == PurchaseOrderStatus.Open || p.Status == PurchaseOrderStatus.PartiallyReceived);
        if (!string.IsNullOrWhiteSpace(q.Search)) query = query.Where(p => p.Number.Contains(q.Search.Trim()));
        var total = await query.CountAsync(ct);
        var page = await query.Include(p => p.Supplier).Include(p => p.Lines).ThenInclude(l => l.FuelProduct)
            .OrderByDescending(p => p.OrderedAt).Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var items = page.Select(p => new PurchaseOrderListItemDto(
            p.Id, p.Number, p.SupplierId, p.Supplier!.Name, p.OrderedAt, p.ExpectedOn, p.Status, p.Total,
            p.Lines.Sum(l => l.OrderedLitres), p.Lines.Sum(l => l.ReceivedLitres),
            string.Join(", ", p.Lines.OrderBy(l => l.FuelProduct!.SortOrder).Select(l => l.FuelProduct!.Code)))).ToList();
        return new PagedResult<PurchaseOrderListItemDto>(items, q.SafePage, q.SafePageSize, total);
    }

    public async Task<PurchaseOrderDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var po = await LoadAsync(id, ct);
        await access.EnsureAccessAsync(po.BranchId, ct);
        return await MapAsync(po, ct);
    }

    public async Task<PurchaseOrderDto> CreateAsync(CreatePurchaseOrderRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        var branch = await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == r.BranchId, ct)
            ?? throw new NotFoundException("Branch", r.BranchId);
        var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == r.SupplierId, ct)
            ?? throw new NotFoundException("Supplier", r.SupplierId);
        if (!supplier.IsActive) throw new BusinessRuleException("This supplier is inactive.");
        var fuelIds = r.Lines.Select(l => l.FuelProductId).ToList();
        var fuels = await db.FuelProducts.AsNoTracking().Where(f => fuelIds.Contains(f.Id)).ToListAsync(ct);
        if (fuels.Count != fuelIds.Count) throw new BusinessRuleException("One of the fuels does not exist.");
        if (fuels.Any(f => !f.IsActive)) throw new BusinessRuleException("One of the fuels is inactive.");

        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var today = BusinessDay.Of(now, settings.TimeZone, settings.BusinessDayCutoff);
        if (r.ExpectedOn is { } exp && exp < today) throw new BusinessRuleException("The expected date cannot be in the past.");

        var lines = r.Lines.Select(l => new PurchaseOrderLine
        {
            FuelProductId = l.FuelProductId, OrderedLitres = Vat.Litres(l.OrderedLitres), UnitCost = decimal.Round(l.UnitCost, 4),
        }).ToList();
        var net = Vat.Money(lines.Sum(l => l.OrderedLitres * l.UnitCost));
        var vat = Vat.Money(net * settings.VatRate / 100m);

        for (var attempt = 1; ; attempt++)
        {
            var prefix = $"PO-{branch.Code}-{today.Year}-";
            var last = await db.PurchaseOrders.AsNoTracking().Where(p => p.BranchId == branch.Id && p.Number.StartsWith(prefix))
                .Select(p => p.Number).ToListAsync(ct);
            var next = last.Select(n => int.TryParse(n[prefix.Length..], out var v) ? v : 0).DefaultIfEmpty(0).Max() + 1;
            var po = new PurchaseOrder
            {
                BranchId = branch.Id, SupplierId = supplier.Id, Number = $"{prefix}{next:0000}", OrderedAt = now, ExpectedOn = r.ExpectedOn,
                Status = PurchaseOrderStatus.Open, NetTotal = net, VatTotal = vat, Total = net + vat,
                Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim(),
                Lines = lines.Select(l => new PurchaseOrderLine { FuelProductId = l.FuelProductId, OrderedLitres = l.OrderedLitres, UnitCost = l.UnitCost }).ToList(),
            };
            db.PurchaseOrders.Add(po);
            try
            {
                await db.SaveChangesAsync(ct);
                return await GetAsync(po.Id, ct);
            }
            catch (DbUpdateException) when (attempt < MaxNumberAttempts)
            {
                // Another manager took this number at the same moment; read the sequence again.
                db.DiscardChanges();
            }
        }
    }

    public async Task<PurchaseOrderDto> CancelAsync(Guid id, ReasonRequest r, CancellationToken ct = default)
    {
        var po = await LoadAsync(id, ct, track: true);
        await access.EnsureAccessAsync(po.BranchId, ct);
        if (po.Status != PurchaseOrderStatus.Open)
            throw new BusinessRuleException("Only an order with nothing received can be cancelled. Close it short instead.");
        po.Status = PurchaseOrderStatus.Cancelled;
        po.CancelledAt = clock.GetUtcNow().UtcDateTime;
        po.CancelReason = r.Reason.Trim();
        await db.SaveChangesAsync(ct);
        return await MapAsync(po, ct);
    }

    public async Task<PurchaseOrderDto> CompleteAsync(Guid id, CancellationToken ct = default)
    {
        var po = await LoadAsync(id, ct, track: true);
        await access.EnsureAccessAsync(po.BranchId, ct);
        if (po.Status != PurchaseOrderStatus.PartiallyReceived)
            throw new BusinessRuleException("Only a partly received order can be closed short.");
        po.Status = PurchaseOrderStatus.Received;
        await db.SaveChangesAsync(ct);
        return await MapAsync(po, ct);
    }

    private async Task<PurchaseOrder> LoadAsync(Guid id, CancellationToken ct, bool track = false)
    {
        var q = db.PurchaseOrders.Include(p => p.Supplier).Include(p => p.Lines).ThenInclude(l => l.FuelProduct).AsQueryable();
        if (!track) q = q.AsNoTracking();
        return await q.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Purchase order", id);
    }

    private async Task<PurchaseOrderDto> MapAsync(PurchaseOrder p, CancellationToken ct)
    {
        var deliveries = await db.FuelDeliveries.AsNoTracking().Where(d => d.PurchaseOrderId == p.Id).Include(d => d.Tank)
            .OrderBy(d => d.DeliveredAt).ToListAsync(ct);
        var invoices = await db.SupplierInvoices.AsNoTracking().Where(i => i.PurchaseOrderId == p.Id)
            .OrderBy(i => i.InvoiceDate).Select(i => new PurchaseOrderInvoiceDto(i.Id, i.InvoiceNumber, i.Total, i.Status)).ToListAsync(ct);
        var names = await users.GetNamesAsync(p.CreatedBy is { } by ? [by] : [], ct);
        return new PurchaseOrderDto(
            p.Id, p.BranchId, p.Number, p.SupplierId, p.Supplier!.Name, p.OrderedAt, p.ExpectedOn, p.Status, p.NetTotal, p.VatTotal, p.Total,
            p.Notes, p.CancelReason,
            p.Lines.OrderBy(l => l.FuelProduct!.SortOrder).Select(l => new PurchaseOrderLineDto(
                l.Id, l.FuelProduct!.ToDto(), l.OrderedLitres, l.UnitCost, l.ReceivedLitres,
                Math.Max(0, l.OrderedLitres - l.ReceivedLitres), Vat.Money(l.OrderedLitres * l.UnitCost))).ToList(),
            deliveries.Select(d => new PurchaseOrderDeliveryDto(d.Id, d.DeliveredAt, d.DeliveryNoteNumber, d.Tank!.Number, d.ReceivedLitres)).ToList(),
            invoices,
            p.CreatedBy is { } id ? names.GetValueOrDefault(id, "—") : "—");
    }
}
