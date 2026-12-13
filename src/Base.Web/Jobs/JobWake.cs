namespace Base.Web;

/// <summary>
/// Ends the sleep of the job runner and of the queue's workers early (decision 625): code that has made something due calls <see cref="Wake"/> (after its transaction committed) instead of waiting for the next grain. It is its own singleton, so the rest of
/// the app depends on a signal and not on a hosted service. A wake that comes while a runner is busy is kept: the next sleep of that runner ends at once.
/// </summary>
public sealed class JobWake
{
    private readonly object _gate = new();
    private TaskCompletionSource _next = New();
    private long _version;

    private static TaskCompletionSource New() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Tells every waiting runner and worker to look now.</summary>
    public void Wake()
    {
        TaskCompletionSource done;
        lock (_gate)
        {
            _version++;
            done = _next;
            _next = New();
        }
        done.TrySetResult();
    }

    /// <summary>The number of wakes so far; a runner reads it BEFORE it works and gives it to <see cref="SleepAsync"/>, so a wake during the work is not lost.</summary>
    public long Version { get { lock (_gate) return _version; } }

    /// <summary>
    /// Sleeps for <paramref name="time"/> on <paramref name="clock"/>, or until a wake that came after <paramref name="seen"/> (a wake that already came ends it at once). Returns true when it was woken, false when the time was up.
    /// A cancelled <paramref name="ct"/> throws.
    /// </summary>
    public async Task<bool> SleepAsync(TimeSpan time, long seen, TimeProvider clock, CancellationToken ct)
    {
        Task next;
        lock (_gate)
        {
            if (_version != seen) return true;
            next = _next.Task;
        }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var delay = Task.Delay(time, clock, stop.Token);
        var first = await Task.WhenAny(next, delay);
        await stop.CancelAsync();
        ct.ThrowIfCancellationRequested();
        return first == next;
    }
}
