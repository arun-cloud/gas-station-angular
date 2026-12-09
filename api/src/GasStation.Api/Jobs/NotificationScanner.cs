using GasStation.Application.Insights;
using GasStation.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GasStation.Api.Jobs;

public sealed class NotificationOptions
{
    public const string Section = "Notifications";
    /// <summary>Turn the background scan off, e.g. in tests or on a second API instance.</summary>
    public bool ScanEnabled { get; set; } = true;
    public int ScanMinutes { get; set; } = 5;
}

/// <summary>Every few minutes, raises and resolves alerts for every active branch.</summary>
public sealed class NotificationScanner(IServiceScopeFactory scopes, IOptions<NotificationOptions> options, ILogger<NotificationScanner> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.ScanEnabled) return;
        var every = TimeSpan.FromMinutes(Math.Clamp(options.Value.ScanMinutes, 1, 1440));
        // Let migrations and seeding finish first.
        try { await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken); } catch (OperationCanceledException) { return; }
        using var timer = new PeriodicTimer(every);
        do
        {
            await ScanAllAsync(stoppingToken);
        } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    private async Task ScanAllAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<INotificationService>();
        List<Guid> branches;
        try { branches = await db.Branches.AsNoTracking().Where(b => b.IsActive).Select(b => b.Id).ToListAsync(ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Notification scan could not list branches"); return; }
        foreach (var id in branches)
        {
            try
            {
                var raised = await service.ScanAsync(id, ct);
                if (raised > 0) logger.LogInformation("Raised {Count} alerts for branch {BranchId}", raised, id);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Notification scan failed for branch {BranchId}", id);
                db.ChangeTracker.Clear();
            }
        }
    }
}
