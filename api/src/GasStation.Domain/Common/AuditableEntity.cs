namespace GasStation.Domain.Common;

/// <summary>
/// Base type for every persisted business record. Audit fields are filled in
/// automatically by the persistence layer (see AuditableEntityInterceptor).
/// </summary>
public abstract class AuditableEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public Guid? UpdatedBy { get; set; }
}

/// <summary>Marks records that belong to a single branch.</summary>
public interface IBranchScoped
{
    Guid BranchId { get; }
}
