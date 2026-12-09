using System.Text.Json;
using GasStation.Application.Common;
using GasStation.Application.Sales;
using Microsoft.EntityFrameworkCore;

namespace GasStation.Application.Insights;

/// <summary>Read side of the audit trail (Admin only, enforced by the controller policy).</summary>
public sealed class AuditLogService(IAppDbContext db, IUserDirectory users) : IAuditLogService
{
    public async Task<PagedResult<AuditLogDto>> ListAsync(AuditLogQuery q, CancellationToken ct = default)
    {
        var query = db.AuditLogs.AsNoTracking().AsQueryable();
        if (q.From is { } f) { var start = f.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); query = query.Where(a => a.OccurredAt >= start); }
        if (q.To is { } t) { var end = t.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); query = query.Where(a => a.OccurredAt < end); }
        if (!string.IsNullOrWhiteSpace(q.EntityType)) query = query.Where(a => a.EntityType == q.EntityType);
        if (!string.IsNullOrWhiteSpace(q.Action)) query = query.Where(a => a.Action == q.Action);
        if (q.UserId is { } u) query = query.Where(a => a.UserId == u);
        if (q.BranchId is { } b) query = query.Where(a => a.BranchId == b);
        if (!string.IsNullOrWhiteSpace(q.Search)) query = query.Where(a => a.EntityId.Contains(q.Search.Trim()));

        var total = await query.CountAsync(ct);
        var page = await query.OrderByDescending(a => a.OccurredAt).Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize).ToListAsync(ct);
        var names = await users.GetNamesAsync(page.Where(a => a.UserId is not null).Select(a => a.UserId!.Value), ct);
        var items = page.Select(a => new AuditLogDto(
            a.Id, a.OccurredAt, a.UserId, a.UserId is { } id ? names.GetValueOrDefault(id, "—") : "System", a.Action, a.EntityType, a.EntityId,
            a.BranchId, Parse(a.Changes))).ToList();
        return new PagedResult<AuditLogDto>(items, q.SafePage, q.SafePageSize, total);
    }

    public async Task<IReadOnlyList<string>> EntityTypesAsync(CancellationToken ct = default) =>
        await db.AuditLogs.AsNoTracking().Select(a => a.EntityType).Distinct().OrderBy(x => x).ToListAsync(ct);

    private static IReadOnlyDictionary<string, AuditChange> Parse(string? json)
    {
        if (string.IsNullOrEmpty(json)) return new Dictionary<string, AuditChange>();
        var raw = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string?>>>(json) ?? [];
        return raw.ToDictionary(kv => kv.Key, kv => new AuditChange(
            kv.Value.GetValueOrDefault("old"), kv.Value.GetValueOrDefault("new") ?? kv.Value.GetValueOrDefault("changed")));
    }
}
