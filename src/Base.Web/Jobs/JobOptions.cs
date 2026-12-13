namespace Base.Web;

/// <summary>
/// The pace of the jobs (decision 625, 626). An app that wants other values registers its own <c>JobOptions</c> instance before <c>AddBase</c> (the base adds the defaults only when there is none). Every time is read from the app's <see cref="TimeProvider"/>.
/// </summary>
public sealed record JobOptions
{
    /// <summary>How often the runner wakes (a grain, not a schedule: what is due is decided by the table). A job runs no more often than this.</summary>
    public TimeSpan Grain { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>How long a worker of the queue owns a job without renewing it. A crashed worker's job is taken by another when it is over.</summary>
    public TimeSpan Lease { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>How long a worker of the queue sleeps when there is nothing to take (a <see cref="JobWake"/> ends it early).</summary>
    public TimeSpan QueuePoll { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>The base wait before a job of the queue is tried again; the n-th failure waits <see cref="JobBackoff.Delay"/> of this.</summary>
    public TimeSpan RetryBase { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>How long a finished job stays in the table before the sweep removes it.</summary>
    public TimeSpan KeepDone { get; init; } = TimeSpan.FromDays(7);
}
