namespace Base.Ui;

/// <summary>A span counted back from now, as an address names it (<c>span=7d</c>): the last 24 hours, 7, 30 or 90 days, a year, or everything.</summary>
public enum BackSpan { Day, Week, Month, Quarter, Year, All }

/// <summary>The arithmetic of a <see cref="BackSpan"/> as pure code: its name in an address, how it is read back (a value that is not one is the default), and the moment it starts.</summary>
public static class BackSpans
{
    public const string Param = "span";

    /// <summary>The spans in the order they are offered.</summary>
    public static readonly BackSpan[] Offered = [BackSpan.Day, BackSpan.Week, BackSpan.Month, BackSpan.Quarter, BackSpan.Year, BackSpan.All];

    public static string Name(BackSpan span) => span switch { BackSpan.Day => "24h", BackSpan.Week => "7d", BackSpan.Month => "30d", BackSpan.Quarter => "90d", BackSpan.Year => "1y", _ => "all" };

    public static BackSpan? Parse(string? text) => text switch { "24h" => BackSpan.Day, "7d" => BackSpan.Week, "30d" => BackSpan.Month, "90d" => BackSpan.Quarter, "1y" => BackSpan.Year, "all" => BackSpan.All, _ => null };

    /// <summary>The span an address asks for; anything that is not one of the names is <paramref name="fallback"/>.</summary>
    public static BackSpan FromQuery(string? text, BackSpan fallback = BackSpan.Week) => Parse(text) ?? fallback;

    /// <summary>The moment the span starts, counted back from <paramref name="now"/>; null for <see cref="BackSpan.All"/> (no start). A year is a calendar year back (12 months).</summary>
    public static DateTimeOffset? Start(BackSpan span, DateTimeOffset now) => span switch
    {
        BackSpan.Day => now.AddHours(-24),
        BackSpan.Week => now.AddDays(-7),
        BackSpan.Month => now.AddDays(-30),
        BackSpan.Quarter => now.AddDays(-90),
        BackSpan.Year => now.AddYears(-1),
        _ => null,
    };

    /// <summary>The text key of the label: <c>span.24h</c>, <c>span.7d</c>, ... <c>span.all</c>.</summary>
    public static string Key(BackSpan span) => "span." + Name(span);
}

/// <summary>
/// A chooser for a span counted back from now, as links in the address (beside <see cref="PeriodStepper"/>, which steps through calendar periods): 24 h, 7 d, 30 d, 90 d, 1 y, all. Each is a link to <c>path?span=7d</c> with the rest of the address
/// (<paramref name="keep"/>, already encoded, such as a filter) kept; the chosen one is marked. The page reads it with <see cref="BackSpans.FromQuery"/>. Works without script.
/// </summary>
public sealed class SpanChooser(string path, BackSpan current, string labelKey = "span.label", string? keep = null) : IComponent
{
    public void Write(ref Html h)
    {
        var chips = new Chip[BackSpans.Offered.Length];
        for (var i = 0; i < chips.Length; i++)
        {
            var span = BackSpans.Offered[i];
            var query = BackSpans.Param + "=" + BackSpans.Name(span);
            chips[i] = new Chip(path + (path.Contains('?') ? "&" : "?") + query + (string.IsNullOrEmpty(keep) ? "" : "&" + keep), BackSpans.Key(span), span == current);
        }
        new Chips(labelKey, chips).Write(ref h);
    }
}
