using GasStation.Application.Common;
using GasStation.Application.Stock;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Infrastructure.Persistence;

/// <summary>Supplier names for deliveries, looked up in one query per page.</summary>
public sealed class SupplierNames(IAppDbContext db) : ISupplierNames
{
    public async Task<IReadOnlyDictionary<Guid, string>> GetAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return new Dictionary<Guid, string>();
        return await db.Suppliers.AsNoTracking().Where(s => list.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
    }
}
