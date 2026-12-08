namespace GasStation.Api.Infrastructure;

public static class Policies
{
    public const string AdminOnly = nameof(AdminOnly);
    public const string ManagerOrAdmin = nameof(ManagerOrAdmin);
}
