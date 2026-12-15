using System.Threading.Channels;
using GasStation.Application.Zatca;
using GasStation.Application.Zatca.Phase2;
using Microsoft.Extensions.Options;

namespace GasStation.Api.Jobs;

/// <summary>Wakes the sender; a burst of sales collapses into one wake-up.</summary>
public sealed class ZatcaSubmissionSignal : IZatcaSubmissionSignal
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    public void Notify() => _channel.Writer.TryWrite(true);
    public ChannelReader<bool> Reader => _channel.Reader;
}

/// <summary>
/// Sends signed e-invoices to ZATCA: right after each sale (signalled) and every Zatca:SubmitIntervalSeconds for
/// anything still pending, which is where retries after a failure happen. Runs only while phase 2 is on.
/// Run it on one API instance only (set Zatca__SubmitEnabled=false on the others).
/// </summary>
public sealed class ZatcaSubmissionWorker(
    IServiceScopeFactory scopes, ZatcaSubmissionSignal signal, IOptions<ZatcaOptions> options, ILogger<ZatcaSubmissionWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        if (!o.Phase2Enabled || !o.SubmitEnabled) return;
        var every = TimeSpan.FromSeconds(Math.Clamp(o.SubmitIntervalSeconds, 5, 3600));
        try { await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken); } catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            await RunOnceAsync(o.SubmitBatchSize, stoppingToken);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            wait.CancelAfter(every);
            try { await signal.Reader.ReadAsync(wait.Token); }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { /* interval elapsed */ }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task RunOnceAsync(int batch, CancellationToken ct)
    {
        try
        {
            // Keep going while full batches come back, so a backlog after an outage clears quickly.
            int sent;
            do
            {
                using var scope = scopes.CreateScope();
                sent = await scope.ServiceProvider.GetRequiredService<IZatcaDocumentService>().SubmitDueAsync(Math.Clamp(batch, 1, 500), ct);
            } while (sent >= batch && !ct.IsCancellationRequested);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Sending e-invoices to ZATCA failed; will try again");
        }
    }
}
