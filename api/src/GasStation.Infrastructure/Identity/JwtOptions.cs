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
}
