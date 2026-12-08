using System.ComponentModel.DataAnnotations;

namespace GasStation.Infrastructure.Identity;

/// <summary>Bound from the "Jwt" configuration section (env: Jwt__Key, Jwt__Issuer, ...).</summary>
public sealed class JwtOptions
{
    public const string Section = "Jwt";

    [Required] public string Issuer { get; set; } = string.Empty;
    [Required] public string Audience { get; set; } = string.Empty;
    /// <summary>HMAC signing key, at least 32 characters. Never commit a real value.</summary>
    [Required, MinLength(32)] public string Key { get; set; } = string.Empty;
    [Range(1, 1440)] public int AccessTokenMinutes { get; set; } = 15;
    [Range(1, 90)] public int RefreshTokenDays { get; set; } = 7;
    /// <summary>
    /// A just-rotated refresh token may be presented again for this long (a tab closed or reloaded while the
    /// refresh response was in flight). Within the window a new pair is issued; after it, reuse revokes the family.
    /// </summary>
    [Range(0, 300)] public int RefreshReuseGraceSeconds { get; set; } = 30;
}
