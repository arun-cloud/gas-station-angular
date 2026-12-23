using GasStation.Application.Common;
using GasStation.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Branches;

public sealed class BranchService(IAppDbContext db, IBranchAccessService access) : IBranchService
{
    public async Task<PagedResult<BranchDto>> ListAsync(BranchQuery q, CancellationToken ct = default)
    {
        var allowed = await access.GetAccessibleBranchIdsAsync(ct);
        var query = db.Branches.AsNoTracking();
        if (allowed is not null) query = query.Where(b => allowed.Contains(b.Id));
        if (q.IsActive is not null) query = query.Where(b => b.IsActive == q.IsActive);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim();
            query = query.Where(b => b.Name.Contains(s) || b.Code.Contains(s) || (b.NameAr != null && b.NameAr.Contains(s)));
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(b => b.Code)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize)
            .Select(b => Map(b)).ToListAsync(ct);
        return new PagedResult<BranchDto>(items, q.SafePage, q.SafePageSize, total);
    }

    public async Task<BranchDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        await access.EnsureAccessAsync(id, ct);
        return Map(await LoadAsync(id, ct));
    }

    public async Task<BranchDto> CreateAsync(SaveBranchRequest r, CancellationToken ct = default)
    {
        var company = await db.Companies.OrderBy(c => c.CreatedAt).FirstOrDefaultAsync(ct)
            ?? throw new BusinessRuleException("Set up the company before adding branches.");
        var code = r.Code.Trim().ToUpperInvariant();
        await EnsureCodeIsFreeAsync(code, null, ct);

        var branch = new Branch { CompanyId = company.Id, Code = code, Name = r.Name.Trim() };
        Apply(branch, r);
        db.Branches.Add(branch);
        await db.SaveChangesAsync(ct);
        return Map(branch);
    }

    public async Task<BranchDto> UpdateAsync(Guid id, SaveBranchRequest r, CancellationToken ct = default)
    {
        var branch = await LoadAsync(id, ct);
        var code = r.Code.Trim().ToUpperInvariant();
        await EnsureCodeIsFreeAsync(code, id, ct);
        branch.Code = code;
        Apply(branch, r);
        await db.SaveChangesAsync(ct);
        return Map(branch);
    }

    public async Task<BranchDto> SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        var branch = await LoadAsync(id, ct);
        branch.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        return Map(branch);
    }

    private static void Apply(Branch b, SaveBranchRequest r)
    {
        b.Name = r.Name.Trim();
        b.NameAr = r.NameAr?.Trim();
        b.Address = r.Address?.Trim();
        b.City = r.City?.Trim();
        b.BuildingNumber = string.IsNullOrWhiteSpace(r.BuildingNumber) ? null : r.BuildingNumber.Trim();
        b.District = string.IsNullOrWhiteSpace(r.District) ? null : r.District.Trim();
        b.PostalCode = string.IsNullOrWhiteSpace(r.PostalCode) ? null : r.PostalCode.Trim();
        b.Phone = r.Phone?.Trim();
        if (r.SalesEntry is { } mode) b.SalesEntry = mode; // left out by older clients: keep what is set
    }

    private async Task EnsureCodeIsFreeAsync(string code, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Branches.AnyAsync(b => b.Code == code && b.Id != exceptId, ct))
            throw new ConflictException($"A branch with code '{code}' already exists.");
    }

    private async Task<Branch> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Branches.FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException("Branch", id);

    private static BranchDto Map(Branch b) => new(
        b.Id, b.Code, b.Name, b.NameAr, b.Address, b.City, b.Phone, b.IsActive, b.CreatedAt, b.UpdatedAt,
        b.BuildingNumber, b.District, b.PostalCode, b.SalesEntry);
}
