using GasStation.Domain.Enums;

namespace GasStation.Application.Auth;

public sealed record RegisterRequest(string FullName, string Email, string Password, string? PhoneNumber);
public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);

public sealed record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    CurrentUserDto User);

public sealed record BranchSummaryDto(Guid Id, string Code, string Name, string? NameAr);

public sealed record CurrentUserDto(
    Guid Id,
    string FullName,
    string Email,
    UserRole Role,
    UserStatus Status,
    IReadOnlyList<BranchSummaryDto> Branches);

public interface IAuthService
{
    /// <summary>Creates a pending account that an admin must approve.</summary>
    Task<CurrentUserDto> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct = default);
    Task LogoutAsync(string refreshToken, CancellationToken ct = default);
    Task<CurrentUserDto> GetCurrentUserAsync(CancellationToken ct = default);
}
