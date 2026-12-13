namespace Base.Web;

/// <summary>
/// How long a job waits after it failed (decision 625, 626), the one rule of the timed jobs and the queue: the n-th failure in a row waits <c>max(every, grain) * 2^(n-1)</c>, at most 24 hours. Pure, so a test checks it without a clock.
/// A job that runs at every tick (<c>every</c> zero) waits at least one grain. The queue uses it with the time between tries as <c>every</c>.
/// </summary>
public static class JobBackoff
{
    public static readonly TimeSpan Longest = TimeSpan.FromHours(24);

    /// <param name="every">how often the job runs (the queue: its base wait)</param>
    /// <param name="grain">the pace of the runner; no job waits less than this after a failure</param>
    /// <param name="failures">failures in a row, counting the one that just happened (1 for the first); less than 1 counts as 1</param>
    public static TimeSpan Delay(TimeSpan every, TimeSpan grain, int failures)
    {
        var unit = every > grain ? every : grain;
        if (unit >= Longest) return Longest;
        var seconds = unit.TotalSeconds * Math.Pow(2, Math.Min(Math.Max(failures, 1) - 1, 40));      // 2^40 is far above a day for any unit: the exponent is limited only so the number stays finite
        return seconds >= Longest.TotalSeconds ? Longest : TimeSpan.FromSeconds(seconds);
    }
}
