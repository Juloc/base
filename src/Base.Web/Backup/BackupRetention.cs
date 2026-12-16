namespace Base.Web.Backup;

public enum BackupKind { Daily, Update }

/// <summary>One backup set (all the files of one run): its name, when it was made, and whether it is a daily one or one made before an update.</summary>
public sealed record BackupSet(string Name, DateTimeOffset Time, BackupKind Kind = BackupKind.Daily);

/// <summary>
/// Which backup sets to delete. A pure function. Kept: the newest <see cref="NewestKept"/> sets always; every set made within the last <see cref="KeepDays"/> days (up to <c>now</c>) that is the newest of its day (UTC);
/// every <see cref="BackupKind.Update"/> set within those days (an update set is kept as long as a daily one). Everything else goes: older sets, and the extra daily sets of a day beyond its newest.
/// </summary>
public static class BackupRetention
{
    public const int KeepDays = 30;
    public const int NewestKept = 3;

    public static IReadOnlyList<string> ToDelete(IEnumerable<BackupSet> sets, DateTimeOffset now)
    {
        var all = sets.OrderByDescending(s => s.Time).ThenByDescending(s => s.Name, StringComparer.Ordinal).ToList();
        var keep = new HashSet<string>(all.Take(NewestKept).Select(s => s.Name));
        var cutoff = now - TimeSpan.FromDays(KeepDays);
        var days = new HashSet<DateOnly>();
        foreach (var s in all)
        {
            if (s.Time < cutoff) continue;
            // newest first: the first set seen of a day is its newest
            if (days.Add(DateOnly.FromDateTime(s.Time.UtcDateTime)) || s.Kind == BackupKind.Update) keep.Add(s.Name);
        }
        return [.. all.Where(s => !keep.Contains(s.Name)).Select(s => s.Name).OrderBy(n => n, StringComparer.Ordinal)];
    }
}
