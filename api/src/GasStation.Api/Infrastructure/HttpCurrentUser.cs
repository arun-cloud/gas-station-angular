using System.IdentityModel.Tokens.Jwt;
using GasStation.Application.Common;
using GasStation.Domain.Enums;
using GasStation.Infrastructure.Identity;

namespace GasStation.Api.Infrastructure;

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public bool IsAuthenticated => accessor.HttpContext?.User.Identity?.IsAuthenticated == true;

    public Guid? UserId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id) ? id : null;

    public UserRole? Role =>
        Enum.TryParse<UserRole>(accessor.HttpContext?.User.FindFirst(TokenService.RoleClaim)?.Value, out var role) ? role : null;
}
