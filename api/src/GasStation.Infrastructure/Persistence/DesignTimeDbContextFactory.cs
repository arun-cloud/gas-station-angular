using GasStation.Application.Common;
using GasStation.Domain.Enums;
using GasStation.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GasStation.Infrastructure.Persistence;

/// <summary>Used only by `dotnet ef` to build migrations without starting the API.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
                 ?? "Server=localhost,1433;Database=GasStation;User Id=sa;Password=placeholder;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(cs)
            .AddInterceptors(new AuditableEntityInterceptor(new NoUser(), TimeProvider.System))
            .Options;
        return new AppDbContext(options);
    }

    private sealed class NoUser : ICurrentUser
    {
        public bool IsAuthenticated => false;
        public Guid? UserId => null;
        public UserRole? Role => null;
    }
}
