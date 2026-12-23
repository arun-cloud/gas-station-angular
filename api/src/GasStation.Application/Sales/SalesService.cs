using GasStation.Application.Common;
using GasStation.Application.Pricing;
using GasStation.Application.Shifts;
using GasStation.Application.Reconciliation;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Sales;

/// <summary>
/// Records fuel sales as invoices. Prices come from the branch price board at the moment of sale, VAT from
/// company settings. Totals are stored so later price or VAT changes never rewrite history.
/// </summary>
public sealed class SalesService(
    IAppDbContext db, IBranchAccessService access, ICurrentUser user, IFuelPriceService prices,
    IUserDirectory users, IShiftService shifts, TimeProvider clock,
    Zatca.Phase2.IZatcaInvoiceIssuer zatca, Zatca.Phase2.IZatcaSubmissionSignal zatcaSignal) : ISalesService
{
    private const string PaymentCategory = "PAYMENT_METHOD";
    private const int MaxNumberAttempts = 5;

    public async Task<SaleDto> CreateAsync(CreateSaleRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        var cashierId = user.UserId ?? throw new UnauthorizedException("Sign in to record a sale.");

        // Idempotency: a retried request returns the sale that was already written.
        var existing = await FindByClientReferenceAsync(r.BranchId, r.ClientReference, ct);
        if (existing is not null) return await GetAsync(existing.Value, ct);

        var branch = await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == r.BranchId, ct)
            ?? throw new NotFoundException("Branch", r.BranchId);
        if (!branch.IsActive) throw new BusinessRuleException("This branch is inactive and cannot record sales.");

        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        await DayLock.EnsureOpenAsync(db, r.BranchId, BusinessDay.Of(now, settings.TimeZone, settings.BusinessDayCutoff), ct);
        var shiftId = await shifts.OpenShiftIdAsync(r.BranchId, ct);
        if (shiftId is null && settings.RequireOpenShiftForSales)
            throw new BusinessRuleException("Open a shift before recording sales.");

        var methods = await db.ReferenceDataValues.AsNoTracking()
            .Where(v => v.IsActive && v.Category!.Code == PaymentCategory).Select(v => v.Code).ToListAsync(ct);
        var unknown = r.Payments.Select(p => p.Method.Trim().ToUpperInvariant()).FirstOrDefault(m => !methods.Contains(m));
        if (unknown is not null) throw new BusinessRuleException($"Payment method '{unknown}' is not in the payment methods list.");

        var lines = await BuildLinesAsync(r, settings, now, ct);
        var net = lines.Sum(l => l.NetAmount);
        var vat = lines.Sum(l => l.VatAmount);
        var total = lines.Sum(l => l.LineTotal);

        var paid = r.Payments.Sum(p => Vat.Money(p.Amount));
        if (Math.Abs(paid - total) > 0.01m)
            throw new BusinessRuleException($"Payments add up to {paid:0.00} but the sale total is {total:0.00}.");

        var b2b = !string.IsNullOrWhiteSpace(r.CustomerVatNumber);
        var buyer = r.CustomerAddress;
        // Phase 2 clearance needs the buyer's national address on a tax invoice (BR-KSA-63).
        if (b2b && await zatca.IsActiveAsync(r.BranchId, ct) &&
            (buyer is null || string.IsNullOrWhiteSpace(buyer.Street) || string.IsNullOrWhiteSpace(buyer.District)
             || string.IsNullOrWhiteSpace(buyer.City) || !Zatca.Phase2.ZatcaModelFactory.IsDigits(buyer.BuildingNumber, 4)
             || !Zatca.Phase2.ZatcaModelFactory.IsDigits(buyer.PostalCode, 5)))
            throw new BusinessRuleException("A tax invoice needs the customer's address: street, building number, district, city and postal code.");

        for (var attempt = 1; ; attempt++)
        {
            var year = BusinessDay.Of(now, settings.TimeZone, settings.BusinessDayCutoff).Year;
            var seq = await db.InvoiceSequences.FirstOrDefaultAsync(s => s.BranchId == branch.Id && s.Year == year, ct);
            if (seq is null)
            {
                seq = new InvoiceSequence { BranchId = branch.Id, Year = year };
                db.InvoiceSequences.Add(seq);
            }
            seq.LastNumber++;
            seq.Version = Guid.NewGuid();

            var invoice = new SaleInvoice
            {
                BranchId = branch.Id,
                Number = $"{branch.Code}-{year}-{seq.LastNumber:000000}",
                Sequence = seq.LastNumber,
                ClientReference = r.ClientReference,
                IssuedAt = now,
                BusinessDay = BusinessDay.Of(now, settings.TimeZone, settings.BusinessDayCutoff),
                Kind = b2b ? InvoiceKind.Standard : InvoiceKind.Simplified,
                CashierId = cashierId,
                ShiftId = shiftId,
                CustomerName = string.IsNullOrWhiteSpace(r.CustomerName) ? null : r.CustomerName.Trim(),
                CustomerVatNumber = b2b ? r.CustomerVatNumber!.Trim() : null,
                CustomerStreet = b2b ? Clean(buyer?.Street) : null,
                CustomerBuildingNumber = b2b ? Clean(buyer?.BuildingNumber) : null,
                CustomerDistrict = b2b ? Clean(buyer?.District) : null,
                CustomerCity = b2b ? Clean(buyer?.City) : null,
                CustomerPostalCode = b2b ? Clean(buyer?.PostalCode) : null,
                VatRate = settings.VatRate,
                PricesIncludeVat = settings.PricesIncludeVat,
                NetTotal = net,
                VatTotal = vat,
                GrandTotal = total,
                Lines = lines.Select(Clone).ToList(),
                Payments = r.Payments.Select(p => new SalePayment
                {
                    Method = p.Method.Trim().ToUpperInvariant(), Amount = Vat.Money(p.Amount),
                    Reference = string.IsNullOrWhiteSpace(p.Reference) ? null : p.Reference.Trim(),
                }).ToList(),
            };
            invoice.PreviousHash = seq.LastHash ?? Zatca.InvoiceHashChain.Genesis;
            invoice.InvoiceHash = Zatca.InvoiceHashChain.Compute(invoice, invoice.PreviousHash);
            seq.LastHash = invoice.InvoiceHash;
            db.SaleInvoices.Add(invoice);
            await AdjustTanksAsync(invoice.Lines, -1, ct);
            // Phase 2: the signed e-invoice takes the unit's next counter in this same save.
            var eInvoice = await zatca.IssueAsync(invoice, ZatcaDocumentType.Invoice, ct);

            try
            {
                await db.SaveChangesAsync(ct);
                if (eInvoice is not null) zatcaSignal.Notify();
                return await GetAsync(invoice.Id, ct);
            }
            catch (DbUpdateException) when (attempt < MaxNumberAttempts)
            {
                // Either another till took this number (concurrency token) or the same request raced us.
                db.DiscardChanges();
                var raced = await FindByClientReferenceAsync(r.BranchId, r.ClientReference, ct);
                if (raced is not null) return await GetAsync(raced.Value, ct);
            }
        }
    }

    public async Task<SaleDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var inv = await db.SaleInvoices.AsNoTracking()
            .Include(i => i.Branch).ThenInclude(b => b!.Company)
            .Include(i => i.Lines).ThenInclude(l => l.Nozzle).ThenInclude(n => n!.Dispenser)
            .Include(i => i.Lines).ThenInclude(l => l.FuelProduct)
            .Include(i => i.Payments)
            .FirstOrDefaultAsync(i => i.Id == id, ct) ?? throw new NotFoundException("Sale", id);
        await access.EnsureAccessAsync(inv.BranchId, ct);

        var names = await users.GetNamesAsync([inv.CashierId], ct);
        var company = inv.Branch!.Company!;
        var seller = new SellerDto(company.Name, company.NameAr, company.VatNumber,
            inv.Branch.Address ?? company.Address, inv.Branch.Name, inv.Branch.NameAr);
        var qr = ZatcaQr.Build(company.NameAr ?? company.Name, company.VatNumber, inv.IssuedAt, inv.GrandTotal, inv.VatTotal);
        var docs = await db.ZatcaDocuments.AsNoTracking().Where(d => d.SaleInvoiceId == inv.Id)
            .Select(d => new { d.Id, d.Type, d.Status, d.Icv, d.Uuid, d.QrCode }).ToListAsync(ct);
        var invoiceDoc = docs.FirstOrDefault(d => d.Type == ZatcaDocumentType.Invoice);
        var creditDoc = docs.FirstOrDefault(d => d.Type == ZatcaDocumentType.CreditNote);
        var eInvoice = invoiceDoc is null ? null : new SaleEInvoiceDto(invoiceDoc.Id, invoiceDoc.Status, invoiceDoc.Icv, invoiceDoc.Uuid,
            invoiceDoc.QrCode, creditDoc?.Id, creditDoc?.Status);
        var address = inv.CustomerStreet is null && inv.CustomerCity is null ? null
            : new BuyerAddressRequest(inv.CustomerStreet, inv.CustomerBuildingNumber, inv.CustomerDistrict, inv.CustomerCity, inv.CustomerPostalCode);

        return new SaleDto(
            inv.Id, inv.BranchId, inv.Branch.Code, inv.Number, inv.IssuedAt, inv.BusinessDay, inv.Kind, inv.Status,
            inv.CashierId, names.GetValueOrDefault(inv.CashierId, "—"), inv.CustomerName, inv.CustomerVatNumber,
            inv.VatRate, inv.PricesIncludeVat, inv.NetTotal, inv.VatTotal, inv.GrandTotal, inv.VoidedAt, inv.VoidReason,
            inv.Lines.OrderBy(l => l.LineNo).Select(l => new SaleLineDto(
                l.LineNo, l.NozzleId, l.Nozzle?.Dispenser?.Number ?? 0, l.Nozzle?.Number ?? 0, l.FuelProductId,
                l.FuelProduct?.Code ?? "", l.Description, l.Quantity, l.UnitPrice, l.NetAmount, l.VatAmount, l.LineTotal)).ToList(),
            inv.Payments.Select(p => new SalePaymentDto(p.Method, p.Amount, p.Reference)).ToList(),
            seller, qr, address, eInvoice);
    }

    public async Task<PagedResult<SaleListItemDto>> ListAsync(SaleQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var query = Filter(db.SaleInvoices.AsNoTracking().Where(i => i.BranchId == q.BranchId), q.From, q.To);
        if (q.Status is not null) query = query.Where(i => i.Status == q.Status);
        if (!string.IsNullOrWhiteSpace(q.PaymentMethod))
        {
            var m = q.PaymentMethod.Trim().ToUpperInvariant();
            query = query.Where(i => i.Payments.Any(p => p.Method == m));
        }
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(i => i.Number.Contains(s) || (i.CustomerName != null && i.CustomerName.Contains(s))
                || (i.CustomerVatNumber != null && i.CustomerVatNumber.Contains(s)));
        }

        var total = await query.CountAsync(ct);
        var page = await query.OrderByDescending(i => i.IssuedAt).ThenByDescending(i => i.Sequence)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize)
            .Include(i => i.Lines).ThenInclude(l => l.FuelProduct)
            .Include(i => i.Payments)
            .ToListAsync(ct);
        var names = await users.GetNamesAsync(page.Select(i => i.CashierId).Distinct(), ct);

        var items = page.Select(i => new SaleListItemDto(
            i.Id, i.Number, i.IssuedAt, i.BusinessDay, i.Kind, i.Status, names.GetValueOrDefault(i.CashierId, "—"),
            string.Join(", ", i.Lines.OrderBy(l => l.LineNo).Select(l => l.FuelProduct?.Code).Distinct()),
            i.Lines.Sum(l => l.Quantity), i.GrandTotal,
            string.Join(", ", i.Payments.Select(p => p.Method).Distinct()))).ToList();
        return new PagedResult<SaleListItemDto>(items, q.SafePage, q.SafePageSize, total);
    }

    public async Task<SalesSummaryDto> SummaryAsync(Guid branchId, DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var today = BusinessDay.Of(clock.GetUtcNow().UtcDateTime, settings.TimeZone, settings.BusinessDayCutoff);
        var start = from ?? today;
        var end = to ?? start;
        if (end < start) throw new BusinessRuleException("The end date is before the start date.");
        if (end.DayNumber - start.DayNumber > 366) throw new BusinessRuleException("Choose a range of one year or less.");

        // Aggregated in memory: SQLite (demo/tests) cannot sum decimals in SQL, and a year of one branch is small.
        var invoices = await Filter(db.SaleInvoices.AsNoTracking().Where(i => i.BranchId == branchId), start, end)
            .Include(i => i.Lines).ThenInclude(l => l.FuelProduct)
            .Include(i => i.Payments)
            .ToListAsync(ct);
        var done = invoices.Where(i => i.Status == InvoiceStatus.Completed).ToList();
        var lines = done.SelectMany(i => i.Lines).ToList();

        var meter = await MeterSalesQueries.LoadAsync(db, branchId, start, end, ct);

        var totals = new SalesTotalsDto(done.Count, lines.Sum(l => l.Quantity) + meter.Lines.Sum(m => m.Quantity),
            done.Sum(i => i.NetTotal) + meter.Lines.Sum(m => m.NetAmount), done.Sum(i => i.VatTotal) + meter.Lines.Sum(m => m.VatAmount),
            done.Sum(i => i.GrandTotal) + meter.Lines.Sum(m => m.Total));
        var byFuel = lines.Select(l => (l.FuelProductId, l.FuelProduct, l.Quantity, l.LineTotal))
            .Concat(meter.Lines.Select(m => (m.FuelProductId, m.FuelProduct, m.Quantity, LineTotal: m.Total)))
            .GroupBy(l => (l.FuelProductId, Code: l.FuelProduct?.Code ?? "", Sort: l.FuelProduct?.SortOrder ?? 0))
            .OrderBy(g => g.Key.Sort).ThenBy(g => g.Key.Code)
            .Select(g => new FuelTotalDto(g.Key.FuelProductId, g.Key.Code, g.Sum(l => l.Quantity), g.Sum(l => l.LineTotal))).ToList();
        var byPayment = done.SelectMany(i => i.Payments).Select(p => (p.Method, p.Amount))
            .Concat(meter.Payments.Select(p => (p.Method, p.Amount))).GroupBy(p => p.Method)
            .Select(g => new PaymentTotalDto(g.Key, g.Sum(p => p.Amount))).OrderByDescending(p => p.Amount).ToList();
        return new SalesSummaryDto(start, end, totals, byFuel, byPayment, invoices.Count - done.Count);
    }

    public async Task<SaleDto> VoidAsync(Guid id, VoidSaleRequest r, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var inv = await db.SaleInvoices.Include(i => i.Lines).Include(i => i.Payments).FirstOrDefaultAsync(i => i.Id == id, ct)
                ?? throw new NotFoundException("Sale", id);
            await access.EnsureAccessAsync(inv.BranchId, ct);
            if (inv.Status == InvoiceStatus.Voided) throw new ConflictException("This sale is already voided.");
            await DayLock.EnsureOpenAsync(db, inv.BranchId, inv.BusinessDay, ct);

            inv.Status = InvoiceStatus.Voided;
            inv.VoidedAt = clock.GetUtcNow().UtcDateTime;
            inv.VoidedBy = user.UserId;
            inv.VoidReason = r.Reason.Trim();
            await AdjustTanksAsync(inv.Lines, +1, ct);
            // Phase 2: a sale that went to ZATCA is cancelled with a credit note referring to it.
            ZatcaDocument? creditNote = null;
            if (await db.ZatcaDocuments.AnyAsync(d => d.SaleInvoiceId == inv.Id && d.Type == ZatcaDocumentType.Invoice, ct))
                creditNote = await zatca.IssueAsync(inv, ZatcaDocumentType.CreditNote, ct);
            try
            {
                await db.SaveChangesAsync(ct);
                if (creditNote is not null) zatcaSignal.Notify();
                return await GetAsync(id, ct);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxNumberAttempts)
            {
                // Another till took the unit's next counter value at the same moment; read again and retry.
                db.DiscardChanges();
            }
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private async Task<List<SaleInvoiceLine>> BuildLinesAsync(CreateSaleRequest r, CompanySettings settings, DateTime now, CancellationToken ct)
    {
        var nozzleIds = r.Lines.Select(l => l.NozzleId).Distinct().ToList();
        var nozzles = await db.Nozzles.AsNoTracking()
            .Include(n => n.Dispenser).Include(n => n.Tank).ThenInclude(t => t!.FuelProduct)
            .Where(n => nozzleIds.Contains(n.Id)).ToDictionaryAsync(n => n.Id, ct);

        var result = new List<SaleInvoiceLine>();
        var lineNo = 0;
        foreach (var req in r.Lines)
        {
            if (!nozzles.TryGetValue(req.NozzleId, out var nozzle) || nozzle.Dispenser!.BranchId != r.BranchId)
                throw new BusinessRuleException("A selected nozzle does not belong to this branch.");
            if (!nozzle.IsActive || !nozzle.Dispenser.IsActive || !nozzle.Tank!.IsActive)
                throw new BusinessRuleException($"Pump {nozzle.Dispenser.Number} nozzle {nozzle.Number} is not active.");
            if (nozzle.Dispenser.Status is DispenserStatus.Maintenance or DispenserStatus.Offline)
                throw new BusinessRuleException($"Pump {nozzle.Dispenser.Number} is {nozzle.Dispenser.Status.ToString().ToLowerInvariant()} and cannot sell.");

            var product = nozzle.Tank.FuelProduct!;
            var price = await prices.GetPriceAtAsync(r.BranchId, product.Id, now, ct)
                ?? throw new BusinessRuleException($"{product.Name} has no price at this branch. Set a price first.");

            var qty = req.Quantity is { } q
                ? Vat.Litres(q)
                : Vat.LitresForAmount(req.Amount!.Value, price, settings.VatRate, settings.PricesIncludeVat);
            if (qty <= 0) throw new BusinessRuleException("The amount is too small for one litre fraction.");

            decimal netAmount, vatAmount, lineTotal;
            if (req.Amount is { } amount)
            {
                // "Fill 50 SAR": the customer pays exactly the amount, litres are derived.
                lineTotal = Vat.Money(amount);
                netAmount = Vat.Money(lineTotal / (1 + settings.VatRate / 100m));
                vatAmount = lineTotal - netAmount;
            }
            else
            {
                (netAmount, vatAmount, lineTotal) = Vat.Split(qty, price, settings.VatRate, settings.PricesIncludeVat);
            }

            result.Add(new SaleInvoiceLine
            {
                LineNo = ++lineNo,
                NozzleId = nozzle.Id,
                TankId = nozzle.TankId,
                FuelProductId = product.Id,
                Description = product.NameAr is null ? product.Name : $"{product.Name} / {product.NameAr}",
                Quantity = qty,
                UnitPrice = price,
                NetAmount = netAmount,
                VatAmount = vatAmount,
                LineTotal = lineTotal,
            });
        }
        return result;
    }

    /// <summary>Book stock out of (or back into) tanks. Levels may go negative; tank dips (Phase 5) correct drift.</summary>
    private async Task AdjustTanksAsync(IEnumerable<SaleInvoiceLine> lines, int sign, CancellationToken ct)
    {
        foreach (var g in lines.GroupBy(l => l.TankId))
        {
            var tank = await db.Tanks.FirstAsync(t => t.Id == g.Key, ct);
            tank.CurrentLevel += sign * g.Sum(l => l.Quantity);
        }
    }

    private async Task<Guid?> FindByClientReferenceAsync(Guid branchId, Guid clientRef, CancellationToken ct) =>
        await db.SaleInvoices.AsNoTracking().Where(i => i.BranchId == branchId && i.ClientReference == clientRef)
            .Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct);

    private static IQueryable<SaleInvoice> Filter(IQueryable<SaleInvoice> q, DateOnly? from, DateOnly? to)
    {
        if (from is not null) q = q.Where(i => i.BusinessDay >= from);
        if (to is not null) q = q.Where(i => i.BusinessDay <= to);
        return q;
    }

    private static SaleInvoiceLine Clone(SaleInvoiceLine l) => new()
    {
        LineNo = l.LineNo, NozzleId = l.NozzleId, TankId = l.TankId, FuelProductId = l.FuelProductId, Description = l.Description,
        Quantity = l.Quantity, UnitPrice = l.UnitPrice, NetAmount = l.NetAmount, VatAmount = l.VatAmount, LineTotal = l.LineTotal,
    };
}
