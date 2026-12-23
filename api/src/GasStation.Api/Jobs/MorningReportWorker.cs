using GasStation.Application.Automation;

namespace GasStation.Api.Jobs;

/// <summary>Checks every minute whether a branch's morning report is due and sends it. Turn off with Email__SendEnabled=false.</summary>
public sealed class MorningReportWorker(IServiceScopeFactory scopes, IConfiguration config, ILogger<MorningReportWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Email:SendEnabled", true)) return;
        // Let migrations and seeding finish first.
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); } catch (OperationCanceledException) { return; }
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var sent = await scope.ServiceProvider.GetRequiredService<IMorningReportService>().SendDueAsync(stoppingToken);
                if (sent > 0) logger.LogInformation("Sent {Count} morning reports", sent);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogError(ex, "Morning report check failed"); }
        } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
