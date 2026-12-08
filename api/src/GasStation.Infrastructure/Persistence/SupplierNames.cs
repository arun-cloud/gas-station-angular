using GasStation.Application.Stock;

namespace GasStation.Infrastructure.Persistence;

/// <summary>Supplier names for deliveries. Suppliers are added in Phase 6; until then no delivery carries one.</summary>
public sealed class SupplierNames : ISupplierNames
{
    public Task<IReadOnlyDictionary<Guid, string>> GetAsync(IEnumerable<Guid> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
}
