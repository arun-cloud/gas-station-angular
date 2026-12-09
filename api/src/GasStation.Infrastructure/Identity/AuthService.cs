using GasStation.Application.Auth;
using GasStation.Application.Common;
using GasStation.Domain.Entities;
using GasStation.Domain.Enums;
using GasStation.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GasStation.Infrastructure.Identity;

public sealed class AuthService(
    UserManager<ApplicationUser> users,
    AppDbContext db,
    TokenService tokens,
    IOptions<JwtOptions> jwtOptions,
    ICurrentUser currentUser,
    TimeProvider clock) : IAuthService
{
    public async Task<CurrentUserDto> RegisterAsync(RegisterRequest r, CancellationToken ct = default)
    {
        var email = r.Email.Trim().ToLowerInvariant();
        if (await users.FindByEmailAsync(email) is not null)
            throw new ConflictException("An account with this email already exists.");

        var user = new ApplicationUser
        {
            UserName = email, Email = email, FullName = r.FullName.Trim(), PhoneNumber = r.PhoneNumber?.Trim(),
            Role = UserRole.Cashier, Status = UserStatus.Pending,
        };
        var result = await users.CreateAsync(user, r.Password);
        if (!result.Succeeded) throw new BusinessRuleException(string.Join(" ", result.Errors.Select(e => e.Description)));
        return await BuildUserDtoAsync(user, ct);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest r, CancellationToken ct = default)
    {
        var user = await users.FindByEmailAsync(r.Email.Trim().ToLowerInvariant());
        if (user is null) throw new UnauthorizedException();
        if (await users.IsLockedOutAsync(user))
            throw new UnauthorizedException("Too many failed attempts. Try again in a few minutes.");

        if (!await users.CheckPasswordAsync(user, r.Password))
        {
            Audit(user.Id, "SignInFailed");
            await users.AccessFailedAsync(user); // saves the audit row too
            throw new UnauthorizedException();
        }
        await users.ResetAccessFailedCountAsync(user);

        if (user.Status == UserStatus.Pending)
            throw new ForbiddenException("Your account is waiting for administrator approval.");
        if (user.Status == UserStatus.Disabled)
            throw new ForbiddenException("Your account has been disabled.");

        user.LastLoginAt = clock.GetUtcNow().UtcDateTime;
        Audit(user.Id, "SignedIn");
        await users.UpdateAsync(user); // saves the audit row too
        return await IssueTokensAsync(user, ct);
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest r, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var hash = TokenService.Hash(r.RefreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null) throw new UnauthorizedException("Invalid refresh token.");

        var graceful = stored.RevokedAt is { } revokedAt && stored.ReplacedByHash is not null && stored.ExpiresAt > now
            && now - revokedAt <= TimeSpan.FromSeconds(jwtOptions.Value.RefreshReuseGraceSeconds);
        if (!stored.IsActive(now) && !graceful)
        {
            // A revoked token being reused suggests theft: revoke every active token for this user.
            if (stored.RevokedAt is not null && stored.ReplacedByHash is not null)
            {
                await db.RefreshTokens.Where(t => t.UserId == stored.UserId && t.RevokedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
            }
            throw new UnauthorizedException("Session expired. Please sign in again.");
        }

        var user = await users.FindByIdAsync(stored.UserId.ToString());
        if (user is null || user.Status != UserStatus.Active) throw new UnauthorizedException("Account is not active.");

        // Within the grace window the original rotation already happened; issue a sibling pair without re-revoking.
        var response = await IssueTokensAsync(user, ct, graceful ? null : stored);
        return response;
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = TokenService.Hash(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null || stored.RevokedAt is not null) return;
        stored.RevokedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
    }

    public async Task<CurrentUserDto> GetCurrentUserAsync(CancellationToken ct = default)
    {
        var id = currentUser.UserId ?? throw new UnauthorizedException("You must be signed in.");
        var user = await users.FindByIdAsync(id.ToString()) ?? throw new UnauthorizedException("Account not found.");
        return await BuildUserDtoAsync(user, ct);
    }

    private async Task<AuthResponse> IssueTokensAsync(ApplicationUser user, CancellationToken ct, RefreshToken? replacing = null)
    {
        var (access, accessExp) = tokens.CreateAccessToken(user);
        var (refresh, refreshHash, refreshExp) = tokens.CreateRefreshToken();
        var now = clock.GetUtcNow().UtcDateTime;

        if (replacing is not null)
        {
            replacing.RevokedAt = now;
            replacing.ReplacedByHash = refreshHash;
        }
        db.RefreshTokens.Add(new RefreshToken { UserId = user.Id, TokenHash = refreshHash, CreatedAt = now, ExpiresAt = refreshExp });
        await db.SaveChangesAsync(ct);

        return new AuthResponse(access, accessExp, refresh, refreshExp, await BuildUserDtoAsync(user, ct));
    }

    private async Task<CurrentUserDto> BuildUserDtoAsync(ApplicationUser user, CancellationToken ct)
    {
        var branchQuery = db.Branches.AsNoTracking().Where(b => b.IsActive);
        if (user.Role != UserRole.Admin)
            branchQuery = branchQuery.Where(b => b.UserBranches.Any(ub => ub.UserId == user.Id));
        var branches = await branchQuery.OrderBy(b => b.Code)
            .Select(b => new BranchSummaryDto(b.Id, b.Code, b.Name, b.NameAr)).ToListAsync(ct);
        return new CurrentUserDto(user.Id, user.FullName, user.Email ?? string.Empty, user.Role, user.Status, branches);
    }

    /// <summary>Queues a security event; it is written with the next save of the user record.</summary>
    private void Audit(Guid userId, string action) => db.AuditLogs.Add(new AuditLog
    {
        OccurredAt = clock.GetUtcNow().UtcDateTime, UserId = userId, Action = action, EntityType = "ApplicationUser", EntityId = userId.ToString(),
    });
}
