using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Purchasing;

/// <summary>Supplier master data, shared by all branches, with what each branch the user can see owes them.</summary>
public sealed class SupplierService(IAppDbContext db, IBranchAccessService access, TimeProvider clock) : ISupplierService
{
    public async Task<PagedResult<SupplierDto>> ListAsync(SupplierQuery q, CancellationToken ct = default)
    {
        var query = db.Suppliers.AsNoTracking();
        if (q.Active is { } active) query = query.Where(s => s.IsActive == active);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim();
            query = query.Where(s => s.Name.Contains(term) || (s.NameAr != null && s.NameAr.Contains(term)) || s.Code.Contains(term)
                || (s.VatNumber != null && s.VatNumber.Contains(term)));
        }
        var total = await query.CountAsync(ct);
        var page = await query.OrderBy(s => s.Name).Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var balances = await BalancesAsync(page.Select(s => s.Id).ToList(), ct);
        return new PagedResult<SupplierDto>(page.Select(s => Map(s, balances)).ToList(), q.SafePage, q.SafePageSize, total);
    }

    public async Task<SupplierDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var s = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Supplier", id);
        return Map(s, await BalancesAsync([id], ct));
    }

    public async Task<SupplierDto> CreateAsync(SaveSupplierRequest r, CancellationToken ct = default)
    {
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.Suppliers.AnyAsync(s => s.Code == code, ct)) throw new ConflictException($"Supplier code '{code}' is already used.");
        var s = new Supplier { Code = code, Name = r.Name.Trim() };
        Apply(s, r);
        db.Suppliers.Add(s);
        await db.SaveChangesAsync(ct);
        return Map(s, new Dictionary<Guid, (decimal, decimal)>());
    }

    public async Task<SupplierDto> UpdateAsync(Guid id, SaveSupplierRequest r, CancellationToken ct = default)
    {
        var s = await db.Suppliers.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Supplier", id);
        var code = r.Code.Trim().ToUpperInvariant();
        if (code != s.Code && await db.Suppliers.AnyAsync(x => x.Code == code, ct))
            throw new ConflictException($"Supplier code '{code}' is already used.");
        s.Code = code;
        s.Name = r.Name.Trim();
        Apply(s, r);
        await db.SaveChangesAsync(ct);
        return Map(s, await BalancesAsync([id], ct));
    }

    private static void Apply(Supplier s, SaveSupplierRequest r)
    {
        s.NameAr = Trim(r.NameAr);
        s.VatNumber = Trim(r.VatNumber);
        s.ContactName = Trim(r.ContactName);
        s.Phone = Trim(r.Phone);
        s.Email = Trim(r.Email)?.ToLowerInvariant();
        s.Address = Trim(r.Address);
        s.PaymentTermsDays = r.PaymentTermsDays;
        s.IsActive = r.IsActive;
    }

    /// <summary>Outstanding and overdue per supplier, over the branches the user can see.</summary>
    private async Task<IReadOnlyDictionary<Guid, (decimal Outstanding, decimal Overdue)>> BalancesAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return new Dictionary<Guid, (decimal, decimal)>();
        var branches = await access.GetAccessibleBranchIdsAsync(ct);
        var query = db.SupplierInvoices.AsNoTracking().Where(i => ids.Contains(i.SupplierId)
            && (i.Status == SupplierInvoiceStatus.Unpaid || i.Status == SupplierInvoiceStatus.PartiallyPaid));
        if (branches is not null) query = query.Where(i => branches.Contains(i.BranchId));
        var rows = await query.Select(i => new { i.SupplierId, i.Total, i.PaidAmount, i.DueDate }).ToListAsync(ct);
        var settings = await BusinessDay.LoadSettingsAsync(db, ct);
        var today = BusinessDay.Of(clock.GetUtcNow().UtcDateTime, settings.TimeZone, settings.BusinessDayCutoff);
        return rows.GroupBy(r => r.SupplierId).ToDictionary(g => g.Key, g => (
            g.Sum(r => r.Total - r.PaidAmount),
            g.Where(r => r.DueDate < today).Sum(r => r.Total - r.PaidAmount)));
    }

    private static SupplierDto Map(Supplier s, IReadOnlyDictionary<Guid, (decimal Outstanding, decimal Overdue)> b)
    {
        var (outstanding, overdue) = b.GetValueOrDefault(s.Id);
        return new SupplierDto(s.Id, s.Code, s.Name, s.NameAr, s.VatNumber, s.ContactName, s.Phone, s.Email, s.Address,
            s.PaymentTermsDays, s.IsActive, outstanding, overdue);
    }

    private static string? Trim(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
