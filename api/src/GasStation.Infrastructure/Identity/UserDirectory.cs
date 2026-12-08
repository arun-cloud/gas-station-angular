using GasStation.Application.Sales;
using GasStation.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Infrastructure.Identity;

/// <summary>Resolves user ids to display names for business records (sales, shifts, logs).</summary>
public sealed class UserDirectory(AppDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return new Dictionary<Guid, string>();
        return await db.Users.AsNoTracking().Where(u => list.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
    }
}
