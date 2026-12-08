using GasStation.Application.Auth;
using GasStation.Application.Common;
using GasStation.Application.Users;
using GasStation.Domain.Entities;
using GasStation.Domain.Enums;
using GasStation.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Infrastructure.Identity;

public sealed class UserAdminService(UserManager<ApplicationUser> users, AppDbContext db, ICurrentUser currentUser)
    : IUserAdminService
{
    public async Task<PagedResult<UserListItemDto>> ListAsync(UserQuery q, CancellationToken ct = default)
    {
        var query = db.Users.AsNoTracking();
        if (q.Status is not null) query = query.Where(u => u.Status == q.Status);
        if (q.Role is not null) query = query.Where(u => u.Role == q.Role);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = q.Search.Trim().ToLower();
            query = query.Where(u => u.FullName.ToLower().Contains(s) || u.Email!.Contains(s));
        }

        var total = await query.CountAsync(ct);
        var page = await query.OrderBy(u => u.Status).ThenBy(u => u.FullName)
            .Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var branchMap = await LoadBranchesAsync(page.Select(u => u.Id).ToList(), ct);
        var items = page.Select(u => Map(u, branchMap)).ToList();
        return new PagedResult<UserListItemDto>(items, q.SafePage, q.SafePageSize, total);
    }

    public async Task<UserListItemDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var user = await LoadAsync(id);
        return Map(user, await LoadBranchesAsync([id], ct));
    }

    public async Task<UserListItemDto> CreateAsync(CreateUserRequest r, CancellationToken ct = default)
    {
        var email = r.Email.Trim().ToLowerInvariant();
        if (await users.FindByEmailAsync(email) is not null)
            throw new ConflictException("An account with this email already exists.");
        await EnsureBranchesExistAsync(r.BranchIds, ct);

        var user = new ApplicationUser
        {
            UserName = email, Email = email, FullName = r.FullName.Trim(), PhoneNumber = r.PhoneNumber?.Trim(),
            Role = r.Role, Status = UserStatus.Active, EmailConfirmed = true,
        };
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var result = await users.CreateAsync(user, r.Password);
        if (!result.Succeeded) throw new BusinessRuleException(string.Join(" ", result.Errors.Select(e => e.Description)));
        await ReplaceBranchesAsync(user, r.BranchIds, ct);
        await tx.CommitAsync(ct);
        return await GetAsync(user.Id, ct);
    }

    public async Task<UserListItemDto> UpdateAsync(Guid id, UpdateUserRequest r, CancellationToken ct = default)
    {
        var user = await LoadAsync(id);
        GuardSelfDemotion(user, r.Role);
        await EnsureBranchesExistAsync(r.BranchIds, ct);

        user.FullName = r.FullName.Trim();
        user.PhoneNumber = r.PhoneNumber?.Trim();
        user.Role = r.Role;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await SaveUserAsync(user);
        await ReplaceBranchesAsync(user, r.BranchIds, ct);
        await tx.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<UserListItemDto> ApproveAsync(Guid id, ApproveUserRequest r, CancellationToken ct = default)
    {
        var user = await LoadAsync(id);
        if (user.Status != UserStatus.Pending) throw new BusinessRuleException("Only pending accounts can be approved.");
        await EnsureBranchesExistAsync(r.BranchIds, ct);

        user.Role = r.Role;
        user.Status = UserStatus.Active;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await SaveUserAsync(user);
        await ReplaceBranchesAsync(user, r.BranchIds, ct);
        await tx.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<UserListItemDto> SetStatusAsync(Guid id, UserStatus status, CancellationToken ct = default)
    {
        var user = await LoadAsync(id);
        if (id == currentUser.UserId && status != UserStatus.Active)
            throw new BusinessRuleException("You cannot disable your own account.");
        if (status == UserStatus.Pending) throw new BusinessRuleException("An account cannot be moved back to pending.");
        user.Status = status;
        await SaveUserAsync(user);

        if (status == UserStatus.Disabled)
        {
            // Sign the user out everywhere.
            await db.RefreshTokens.Where(t => t.UserId == id && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow), ct);
        }
        return await GetAsync(id, ct);
    }

    private void GuardSelfDemotion(ApplicationUser user, UserRole newRole)
    {
        if (user.Id == currentUser.UserId && user.Role == UserRole.Admin && newRole != UserRole.Admin)
            throw new BusinessRuleException("You cannot remove your own administrator role.");
    }

    private async Task SaveUserAsync(ApplicationUser user)
    {
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded) throw new BusinessRuleException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }

    private async Task EnsureBranchesExistAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var distinct = ids.Distinct().ToList();
        var found = await db.Branches.CountAsync(b => distinct.Contains(b.Id), ct);
        if (found != distinct.Count) throw new BusinessRuleException("One or more branches do not exist.");
    }

    private async Task ReplaceBranchesAsync(ApplicationUser user, IReadOnlyList<Guid> branchIds, CancellationToken ct)
    {
        var existing = await db.UserBranches.Where(ub => ub.UserId == user.Id).ToListAsync(ct);
        db.UserBranches.RemoveRange(existing);
        // Admins have company-wide access, so no explicit branch rows are kept for them.
        if (user.Role != UserRole.Admin)
        {
            foreach (var branchId in branchIds.Distinct())
                db.UserBranches.Add(new UserBranch { UserId = user.Id, BranchId = branchId });
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task<ApplicationUser> LoadAsync(Guid id) =>
        await users.FindByIdAsync(id.ToString()) ?? throw new NotFoundException("User", id);

    private async Task<Dictionary<Guid, List<BranchSummaryDto>>> LoadBranchesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var rows = await db.UserBranches.AsNoTracking().Where(ub => userIds.Contains(ub.UserId))
            .Select(ub => new { ub.UserId, Branch = new BranchSummaryDto(ub.Branch!.Id, ub.Branch.Code, ub.Branch.Name, ub.Branch.NameAr) })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.UserId).ToDictionary(g => g.Key, g => g.Select(r => r.Branch).OrderBy(b => b.Code).ToList());
    }

    private static UserListItemDto Map(ApplicationUser u, Dictionary<Guid, List<BranchSummaryDto>> branches) => new(
        u.Id, u.FullName, u.Email ?? string.Empty, u.PhoneNumber, u.Role, u.Status,
        branches.TryGetValue(u.Id, out var list) ? list : [], u.CreatedAt);
}
