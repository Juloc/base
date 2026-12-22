using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Base.Web;

/// <summary>Removes once a day what the server no longer needs to remember of the offline sets (decision 908): action numbers after 30 days, devices after 60.</summary>
internal sealed class OfflinePurgeWorker(OfflineStore store, ILogger<OfflinePurgeWorker> log, ErrorBuffer? errors = null) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1));
        try
        {
            do
            {
                try { await store.PurgeAsync(stoppingToken); }
                catch (Exception e) when (!stoppingToken.IsCancellationRequested) { log.LogWarning(e, "The housekeeping of the offline sets failed; it is tried again tomorrow."); errors?.Worker(nameof(OfflinePurgeWorker), e); }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { /* the server stops */ }
    }
}
