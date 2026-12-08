using GasStation.Application.Common;
using GasStation.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Infrastructure.Identity;

/// <summary>Admins see every branch; managers and cashiers only their assigned branches.</summary>
public sealed class BranchAccessService(AppDbContext db, ICurrentUser user) : IBranchAccessService
{
    private IReadOnlyCollection<Guid>? _cache;
    private bool _loaded;

    public async Task<IReadOnlyCollection<Guid>?> GetAccessibleBranchIdsAsync(CancellationToken ct = default)
    {
        if (_loaded) return _cache;
        if (!user.IsAuthenticated || user.UserId is null) throw new UnauthorizedException("You must be signed in.");

        _cache = user.IsAdmin
            ? null
            : await db.UserBranches.AsNoTracking().Where(ub => ub.UserId == user.UserId)
                .Select(ub => ub.BranchId).ToListAsync(ct);
        _loaded = true;
        return _cache;
    }

    public async Task EnsureAccessAsync(Guid branchId, CancellationToken ct = default)
    {
        var allowed = await GetAccessibleBranchIdsAsync(ct);
        if (allowed is not null && !allowed.Contains(branchId))
            throw new ForbiddenException("You do not have access to this branch.");
    }
}
