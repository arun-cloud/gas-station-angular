using GasStation.Domain.Enums;

namespace GasStation.Application.Common;

/// <summary>The signed-in user for the current request.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid? UserId { get; }
    UserRole? Role { get; }
    bool IsAdmin => Role == UserRole.Admin;
}

/// <summary>Checks whether the current user may act on a branch.</summary>
public interface IBranchAccessService
{
    /// <summary>Branch ids the current user can see. Null means every branch (admin).</summary>
    Task<IReadOnlyCollection<Guid>?> GetAccessibleBranchIdsAsync(CancellationToken ct = default);
    Task EnsureAccessAsync(Guid branchId, CancellationToken ct = default);
}
