using Microsoft.Extensions.Hosting;

namespace Base.Web.Files;

/// <summary>Sweeps the cache of the path thumbnails (FILE-08) at the start and then once a day, so a quiet app does not keep old thumbnails until the next 200th render (<see cref="PathThumbs.Sweep"/>). Only for an app that sets <see cref="PathFilesOptions.Thumbs"/>.</summary>
internal sealed class PathThumbSweeper(PathThumbs thumbs) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromDays(1));
            do { await Task.Run(thumbs.Sweep, stoppingToken); }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { /* the server stops */ }
    }
}
