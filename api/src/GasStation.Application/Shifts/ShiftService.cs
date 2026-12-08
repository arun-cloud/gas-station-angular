using GasStation.Application.Common;
using GasStation.Application.Equipment;
using GasStation.Application.Sales;
using GasStation.Application.Reconciliation;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Shifts;

/// <summary>Code of the cash payment method in the PAYMENT_METHOD list. Cash is what the drawer must account for.</summary>
public static class PaymentMethods
{
    public const string Cash = "CASH";
}

public sealed class ShiftService(
    IAppDbContext db, IBranchAccessService access, ICurrentUser user, IUserDirectory users, TimeProvider clock) : IShiftService
{
    public async Task<Guid?> OpenShiftIdAsync(Guid branchId, CancellationToken ct = default) =>
        await db.Shifts.AsNoTracking().Where(s => s.BranchId == branchId && s.Status == ShiftStatus.Open)
            .Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);

    public async Task<ShiftDto?> GetCurrentAsync(Guid branchId, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(branchId, ct);
        var id = await OpenShiftIdAsync(branchId, ct);
        return id is null ? null : await GetAsync(id.Value, ct);
    }

    public async Task<ShiftDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var shift = await LoadAsync(id, tracking: false, ct);
        await access.EnsureAccessAsync(shift.BranchId, ct);
        return await MapAsync(shift, ct);
    }

    public async Task<PagedResult<ShiftListItemDto>> ListAsync(ShiftQuery q, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(q.BranchId, ct);
        var query = db.Shifts.AsNoTracking().Where(s => s.BranchId == q.BranchId);
        if (q.From is not null) query = query.Where(s => s.BusinessDay >= q.From);
        if (q.To is not null) query = query.Where(s => s.BusinessDay <= q.To);
        var total = await query.CountAsync(ct);
        var page = await query.OrderByDescending(s => s.OpenedAt)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var names = await users.GetNamesAsync(page.Select(s => s.OpenedBy), ct);
        var items = page.Select(s => new ShiftListItemDto(s.Id, s.BusinessDay, s.Number, s.Status, s.OpenedAt, s.ClosedAt,
            names.GetValueOrDefault(s.OpenedBy, "—"), s.CashVariance)).ToList();
        return new PagedResult<ShiftListItemDto>(items, q.SafePage, q.SafePageSize, total);
    }

    public async Task<ShiftDto> OpenAsync(OpenShiftRequest r, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(r.BranchId, ct);
        var userId = user.UserId ?? throw new UnauthorizedException("Sign in to open a shift.");
        if (!await db.Branches.AnyAsync(b => b.Id == r.BranchId && b.IsActive, ct))
            throw new BusinessRuleException("This branch is inactive.");
        if (await OpenShiftIdAsync(r.BranchId, ct) is not null)
            throw new ConflictException("A shift is already open at this branch. Close it first.");

        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var day = BusinessDay.Of(now, settings.TimeZone, settings.BusinessDayCutoff);
        await DayLock.EnsureOpenAsync(db, r.BranchId, day, ct);
        var number = await db.Shifts.Where(s => s.BranchId == r.BranchId && s.BusinessDay == day).CountAsync(ct) + 1;

        var nozzles = await db.Nozzles.AsNoTracking()
            .Where(n => n.IsActive && n.Dispenser!.IsActive && n.Dispenser.BranchId == r.BranchId).ToListAsync(ct);
        var overrides = (r.Readings ?? []).ToDictionary(x => x.NozzleId, x => x.OpeningReading);
        if (overrides.Keys.Any(k => nozzles.All(n => n.Id != k)))
            throw new BusinessRuleException("A reading was given for a nozzle that is not active at this branch.");

        var shift = new Shift
        {
            BranchId = r.BranchId, BusinessDay = day, Number = number, OpenedAt = now, OpenedBy = userId,
            OpeningFloat = Vat.Money(r.OpeningFloat), OpeningNotes = Trim(r.Notes),
            Readings = nozzles.Select(n => new ShiftNozzleReading
            {
                NozzleId = n.Id,
                OpeningReading = overrides.GetValueOrDefault(n.Id, n.TotalizerReading),
            }).ToList(),
        };
        db.Shifts.Add(shift);
        if (shift.OpeningFloat > 0)
        {
            db.CashMovements.Add(new CashMovement
            {
                BranchId = r.BranchId, ShiftId = shift.Id, Kind = CashMovementKind.FloatIssued,
                Amount = -shift.OpeningFloat, OccurredAt = now, Note = $"Shift {day:yyyy-MM-dd} #{number}",
            });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The filtered unique index caught a second till opening at the same moment.
            throw new ConflictException("A shift is already open at this branch. Close it first.");
        }
        return await GetAsync(shift.Id, ct);
    }

    public async Task<ShiftDto> SaveReadingsAsync(Guid id, SaveReadingsRequest r, CancellationToken ct = default)
    {
        var shift = await LoadOpenAsync(id, ct);
        ApplyReadings(shift, r.Readings, requireAll: false);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<ShiftDto> DropAsync(Guid id, CashDropRequest r, CancellationToken ct = default)
    {
        var shift = await LoadOpenAsync(id, ct);
        var cash = await CashAsync(shift, ct);
        var amount = Vat.Money(r.Amount);
        if (amount > cash.Expected)
            throw new BusinessRuleException($"The drawer should hold {cash.Expected:0.00}; a drop cannot be larger.");
        db.CashMovements.Add(new CashMovement
        {
            BranchId = shift.BranchId, ShiftId = shift.Id, Kind = CashMovementKind.Drop, Amount = amount,
            OccurredAt = clock.GetUtcNow().UtcDateTime, Reference = Trim(r.Reference), Note = Trim(r.Note),
        });
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<ShiftDto> CloseAsync(Guid id, CloseShiftRequest r, CancellationToken ct = default)
    {
        var shift = await LoadOpenAsync(id, ct);
        var userId = user.UserId ?? throw new UnauthorizedException("Sign in to close a shift.");
        ApplyReadings(shift, r.Readings, requireAll: true);

        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var cash = await CashAsync(shift, ct);
        var counted = Vat.Money(r.CountedCash);
        var variance = counted - cash.Expected;
        if (Math.Abs(variance) > settings.CashVarianceTolerance && string.IsNullOrWhiteSpace(r.Notes))
            throw new BusinessRuleException(
                $"The drawer is {(variance > 0 ? "over" : "short")} by {Math.Abs(variance):0.00}. Add a note explaining the difference.");

        var invoiced = await InvoicedLitresAsync(shift.Id, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var nozzleIds = shift.Readings.Select(x => x.NozzleId).ToList();
        var nozzles = await db.Nozzles.Where(n => nozzleIds.Contains(n.Id)).ToDictionaryAsync(n => n.Id, ct);
        foreach (var reading in shift.Readings)
        {
            reading.MeterLitres = reading.ClosingReading!.Value - reading.OpeningReading - reading.TestLitres;
            reading.InvoicedLitres = invoiced.GetValueOrDefault(reading.NozzleId);
            // The pump's totalizer carries forward to the next shift's opening reading.
            nozzles[reading.NozzleId].TotalizerReading = reading.ClosingReading.Value;
        }

        shift.Status = ShiftStatus.Closed;
        shift.ClosedAt = now;
        shift.ClosedBy = userId;
        shift.ExpectedCash = cash.Expected;
        shift.CountedCash = counted;
        shift.CashVariance = variance;
        shift.ClosingNotes = Trim(r.Notes);
        if (counted > 0)
        {
            db.CashMovements.Add(new CashMovement
            {
                BranchId = shift.BranchId, ShiftId = shift.Id, Kind = CashMovementKind.ShiftHandover, Amount = counted,
                OccurredAt = now, Note = $"Shift {shift.BusinessDay:yyyy-MM-dd} #{shift.Number}",
            });
        }
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private static void ApplyReadings(Shift shift, IReadOnlyList<ClosingReadingRequest> input, bool requireAll)
    {
        var byNozzle = shift.Readings.ToDictionary(x => x.NozzleId);
        foreach (var x in input)
        {
            if (!byNozzle.TryGetValue(x.NozzleId, out var reading))
                throw new BusinessRuleException("A reading was given for a nozzle that is not part of this shift.");
            if (x.ClosingReading is { } closing)
            {
                if (closing < reading.OpeningReading)
                    throw new BusinessRuleException("A closing reading is lower than its opening reading. Check the meter.");
                if (x.TestLitres > closing - reading.OpeningReading)
                    throw new BusinessRuleException("Test litres cannot exceed the litres the meter moved.");
            }
            reading.ClosingReading = x.ClosingReading;
            reading.TestLitres = Vat.Litres(x.TestLitres);
        }
        if (requireAll && shift.Readings.Any(x => x.ClosingReading is null))
            throw new BusinessRuleException("Enter a closing reading for every nozzle before closing the shift.");
    }

    private async Task<Shift> LoadOpenAsync(Guid id, CancellationToken ct)
    {
        var shift = await LoadAsync(id, tracking: true, ct);
        await access.EnsureAccessAsync(shift.BranchId, ct);
        if (shift.Status != ShiftStatus.Open) throw new ConflictException("This shift is already closed.");
        return shift;
    }

    private async Task<Shift> LoadAsync(Guid id, bool tracking, CancellationToken ct)
    {
        var q = db.Shifts.Include(s => s.Readings).ThenInclude(r => r.Nozzle).ThenInclude(n => n!.Dispenser)
            .Include(s => s.Readings).ThenInclude(r => r.Nozzle).ThenInclude(n => n!.Tank).ThenInclude(t => t!.FuelProduct);
        return await (tracking ? q : q.AsNoTracking()).FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new NotFoundException("Shift", id);
    }

    private async Task<ShiftCashDto> CashAsync(Shift shift, CancellationToken ct)
    {
        // Summed in memory: SQLite (demo/tests) cannot sum decimals in SQL, and one shift is small.
        var cashSales = (await db.SalePayments.AsNoTracking()
            .Where(p => p.Method == PaymentMethods.Cash
                && db.SaleInvoices.Any(i => i.Id == p.InvoiceId && i.ShiftId == shift.Id && i.Status == InvoiceStatus.Completed))
            .Select(p => p.Amount).ToListAsync(ct)).Sum();
        var drops = (await db.CashMovements.AsNoTracking()
            .Where(m => m.ShiftId == shift.Id && m.Kind == CashMovementKind.Drop).Select(m => m.Amount).ToListAsync(ct)).Sum();
        var expected = shift.Status == ShiftStatus.Closed && shift.ExpectedCash is not null
            ? shift.ExpectedCash.Value
            : shift.OpeningFloat + cashSales - drops;
        return new ShiftCashDto(shift.OpeningFloat, cashSales, drops, expected, shift.CountedCash, shift.CashVariance);
    }

    private async Task<Dictionary<Guid, decimal>> InvoicedLitresAsync(Guid shiftId, CancellationToken ct) =>
        (await db.SaleInvoiceLines.AsNoTracking()
            .Where(l => db.SaleInvoices.Any(i => i.Id == l.InvoiceId && i.ShiftId == shiftId && i.Status == InvoiceStatus.Completed))
            .Select(l => new { l.NozzleId, l.Quantity }).ToListAsync(ct))
        .GroupBy(x => x.NozzleId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

    private async Task<ShiftDto> MapAsync(Shift s, CancellationToken ct)
    {
        var drops = await db.CashMovements.AsNoTracking()
            .Where(m => m.ShiftId == s.Id && m.Kind == CashMovementKind.Drop).OrderBy(m => m.OccurredAt).ToListAsync(ct);
        var names = await users.GetNamesAsync(
            new[] { s.OpenedBy }.Concat(s.ClosedBy is { } c ? [c] : []).Concat(drops.Select(d => d.CreatedBy ?? Guid.Empty)), ct);
        var invoiced = await InvoicedLitresAsync(s.Id, ct);
        var cash = await CashAsync(s, ct);

        var invoices = await db.SaleInvoices.AsNoTracking().Include(i => i.Lines).Include(i => i.Payments)
            .Where(i => i.ShiftId == s.Id && i.Status == InvoiceStatus.Completed).ToListAsync(ct);
        var sales = new SalesTotalsDto(invoices.Count, invoices.SelectMany(i => i.Lines).Sum(l => l.Quantity),
            invoices.Sum(i => i.NetTotal), invoices.Sum(i => i.VatTotal), invoices.Sum(i => i.GrandTotal));
        var byPayment = invoices.SelectMany(i => i.Payments).GroupBy(p => p.Method)
            .Select(g => new PaymentTotalDto(g.Key, g.Sum(p => p.Amount))).OrderByDescending(p => p.Amount).ToList();

        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var readings = s.Readings
            .OrderBy(r => r.Nozzle!.Dispenser!.Number).ThenBy(r => r.Nozzle!.Number)
            .Select(r => new ShiftReadingDto(
                r.NozzleId, r.Nozzle!.Dispenser!.Number, r.Nozzle.Number, r.Nozzle.Tank!.FuelProduct!.ToDto(),
                r.OpeningReading, r.ClosingReading, r.TestLitres,
                r.MeterLitres ?? (r.ClosingReading is { } c ? c - r.OpeningReading - r.TestLitres : null),
                r.InvoicedLitres ?? invoiced.GetValueOrDefault(r.NozzleId)))
            .ToList();

        return new ShiftDto(
            s.Id, s.BranchId, s.BusinessDay, s.Number, s.Status, s.OpenedAt, names.GetValueOrDefault(s.OpenedBy, "—"),
            s.ClosedAt, s.ClosedBy is { } cb ? names.GetValueOrDefault(cb, "—") : null, s.OpeningNotes, s.ClosingNotes,
            readings, cash, sales, byPayment,
            drops.Select(d => new ShiftDropDto(d.Id, d.Amount, d.OccurredAt, d.Reference, d.Note,
                d.CreatedBy is { } by ? names.GetValueOrDefault(by, "—") : "—")).ToList(),
            settings.CashVarianceTolerance);
    }

    private static string? Trim(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
