using System.Text.Json;
using GasStation.Application.Common;
using GasStation.Domain.Common;
using GasStation.Domain.Entities;
using GasStation.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace GasStation.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Writes an <see cref="AuditLog"/> row for every create, update and delete of business records and users, in the
/// same save. Runs after <see cref="AuditableEntityInterceptor"/> so the audit fields are already stamped.
/// </summary>
public sealed class AuditTrailInterceptor(ICurrentUser currentUser, TimeProvider clock) : SaveChangesInterceptor
{
    /// <summary>Stamp fields that change on every save and say nothing on their own.</summary>
    private static readonly HashSet<string> Noise = ["CreatedAt", "UpdatedAt", "CreatedBy", "UpdatedBy", "Version", "ConcurrencyStamp", "AccessFailedCount", "LastLoginAt"];

    /// <summary>Never written to the log, whatever entity they are on.</summary>
    private static readonly HashSet<string> Secret = ["PasswordHash", "SecurityStamp", "TokenHash", "NormalizedEmail", "NormalizedUserName"];

    /// <summary>
    /// High-volume records that are their own audit trail (each carries who and when): their creation is not logged
    /// again. Changes to them, such as a void, still are.
    /// </summary>
    private static readonly HashSet<Type> SelfRecordingOnCreate =
        [typeof(SaleInvoice), typeof(SalePayment), typeof(CashMovement), typeof(ShiftNozzleReading), typeof(SupplierPayment)];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Write(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Write(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Write(DbContext? context)
    {
        if (context is null) return;
        var now = clock.GetUtcNow().UtcDateTime;
        var userId = currentUser.UserId;
        var rows = new List<AuditLog>();

        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (entry.Entity is not (AuditableEntity or ApplicationUser)) continue;
            var type = entry.Entity.GetType();
            if (entry.State == EntityState.Added && SelfRecordingOnCreate.Contains(type)) continue;

            var changes = Changes(entry);
            // A tank whose only change is its book level moved because of a sale, void or delivery: those records say why.
            if (entry.State == EntityState.Modified && (changes.Count == 0 || (entry.Entity is Tank && changes.Keys.All(k => k == nameof(Tank.CurrentLevel)))))
                continue;

            rows.Add(new AuditLog
            {
                OccurredAt = now,
                UserId = userId,
                Action = entry.State switch { EntityState.Added => "Created", EntityState.Deleted => "Deleted", _ => "Updated" },
                EntityType = type.Name,
                EntityId = entry.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey())?.CurrentValue?.ToString() ?? "",
                BranchId = entry.Entity switch { IBranchScoped b => b.BranchId, Branch b => b.Id, _ => null },
                Changes = changes.Count == 0 ? null : JsonSerializer.Serialize(changes),
            });
        }
        if (rows.Count > 0) context.Set<AuditLog>().AddRange(rows);
    }

    private static Dictionary<string, Dictionary<string, string?>> Changes(EntityEntry entry)
    {
        var result = new Dictionary<string, Dictionary<string, string?>>();
        foreach (var p in entry.Properties)
        {
            var name = p.Metadata.Name;
            if (Noise.Contains(name) || p.Metadata.IsPrimaryKey()) continue;
            var secret = Secret.Contains(name);
            switch (entry.State)
            {
                case EntityState.Added when p.CurrentValue is not null:
                    result[name] = new() { ["new"] = secret ? "•••" : Text(p.CurrentValue) };
                    break;
                case EntityState.Modified when p.IsModified && !Equals(p.OriginalValue, p.CurrentValue):
                    result[name] = secret ? new() { ["changed"] = "•••" } : new() { ["old"] = Text(p.OriginalValue), ["new"] = Text(p.CurrentValue) };
                    break;
            }
        }
        return result;
    }

    private static string? Text(object? v)
    {
        var s = v switch { null => null, DateTime d => d.ToString("O"), IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture), _ => v.ToString() };
        return s is { Length: > 200 } ? s[..200] + "…" : s;
    }
}
