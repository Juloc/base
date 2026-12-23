using System.Globalization;

namespace Base.Ui;

/// <summary>The colour of a span of a <see cref="DayBar"/>. The words of a span say what it is; the colour only helps to see it again in the legend.</summary>
public enum DayTone { Accent, Info, Neutral, Warn }

/// <summary>
/// One span of a day in minutes after midnight, 0 to 1440. <paramref name="To"/> before <paramref name="From"/> means that it runs over midnight. <paramref name="Words"/> are the app's words for the span (encoded); the legend says
/// <paramref name="Kind"/> instead when it is given ("Window" for the spans "Evening" and "Weekend").
/// </summary>
public readonly record struct DaySpan(int From, int To, DayTone Tone, string Words, string? Kind = null);

/// <summary>One day of a <see cref="DayBar"/>: its spans, perhaps a short label ("Mon", encoded) and whether it is today (only that row has the line of now).</summary>
public sealed record DayBarRow(IReadOnlyList<DaySpan> Spans, string? Label = null, bool Today = false);

/// <summary>
/// A day, or up to seven days, as a bar of 24 hours with coloured spans, the hours 0, 6, 12, 18 and 24 under it and a legend of the tones in use (an entry once). A span that runs over midnight is drawn to the end of its row and its rest
/// at the start of the next row (a single row: at the start of the same bar); the rest of a span in the last of several rows has no row and is only in the words. Positions are classes in steps of a quarter of an hour (no style,
/// SEC-02); the words a screen reader hears have the exact minutes. <see cref="Now"/> is the minute of the day in the zone the app shows (null: no line), as for <see cref="DayRail"/>. No script. Texts <c>daybar.*</c>.
/// </summary>
public sealed class DayBar : IComponent
{
    private const int Day = 1440, Step = 15, Steps = Day / Step;
    private static readonly string[] Left = Names("dbar-l-"), Width = Names("dbar-w-");

    private readonly string _labelKey;
    private readonly IReadOnlyList<DayBarRow> _rows;
    private readonly int? _now;

    public DayBar(string labelKey, IReadOnlyList<DayBarRow> rows)
    {
        ArgumentException.ThrowIfNullOrEmpty(labelKey);
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count is < 1 or > 7) throw new ArgumentException("A day bar has one to seven rows.", nameof(rows));
        foreach (var row in rows)
            foreach (var s in row.Spans)
            {
                if (s.From is < 0 or > Day || s.To is < 0 or > Day) throw new ArgumentOutOfRangeException(nameof(rows), "A span lies between minute 0 and minute 1440.");
                if (s.From == s.To) throw new ArgumentException("A span has a length (a whole day is 0 to 1440).", nameof(rows));
                if (s.Tone is < DayTone.Accent or > DayTone.Warn) throw new ArgumentOutOfRangeException(nameof(rows), "Unknown tone.");
            }
        _labelKey = labelKey;
        _rows = rows;
    }

    /// <summary>The minute of the day to mark in today's row, 0 to 1440; null: no line.</summary>
    public int? Now { get => _now; init => _now = value is null or (>= 0 and <= Day) ? value : throw new ArgumentOutOfRangeException(nameof(Now), "Now is a minute of the day, 0 to 1440."); }

    public void Write(ref Html h)
    {
        h.Use("c/DayBar.css");
        var labels = false;
        foreach (var row in _rows) labels |= row.Label is not null;
        h.Open(Tag.Div); h.Class("dbar"u8); if (!labels) h.Class("bare"u8); h.Set(Attr.Role, "group"); h.AttrT(Attr.AriaLabel, _labelKey);
        for (var i = 0; i < _rows.Count; i++) WriteRow(ref h, i);
        h.Open(Tag.Div); h.Class("dbar-hours"u8); h.Set(Attr.AriaHidden, "true");
        foreach (var hour in (ReadOnlySpan<string>)["0", "6", "12", "18", "24"]) { h.Open(Tag.Span); h.Text(hour); h.Close(Tag.Span); }
        h.Close(Tag.Div);
        WriteLegend(ref h);
        h.Close(Tag.Div);
    }

    private void WriteRow(ref Html h, int index)
    {
        var row = _rows[index];
        // the row whose spans over midnight end here: the one before, or the only row itself
        var before = _rows.Count == 1 ? row : index > 0 ? _rows[index - 1] : null;
        h.Open(Tag.Div); h.Class("dbar-row"u8); if (row.Today) h.Class("today"u8);
        if (row.Label is not null) { h.Open(Tag.Span); h.Class("dbar-label"u8); h.Set(Attr.AriaHidden, "true"); h.Text(row.Label); h.Close(Tag.Span); }
        h.Open(Tag.Span); h.Class("dbar-track"u8); h.Set(Attr.AriaHidden, "true");
        if (before is not null)
            foreach (var s in before.Spans)
                if (s.To < s.From) Piece(ref h, 0, s.To, s.Tone);
        foreach (var s in row.Spans) Piece(ref h, s.From, s.To < s.From ? Day : s.To, s.Tone);
        if (row.Today && Now is { } now) { h.Open(Tag.B); h.Class(Left[StepOf(now)]); h.Close(Tag.B); }
        h.Close(Tag.Span);
        WriteWords(ref h, row, _rows.Count == 1 ? null : before);
        h.Close(Tag.Div);
    }

    private static void Piece(ref Html h, int from, int to, DayTone tone)
    {
        if (from >= to) return;
        var a = Math.Min(StepOf(from), Steps - 1);
        var b = Math.Clamp(StepOf(to), a + 1, Steps);        // a span shorter than a step is still seen
        h.Open(Tag.I); h.Class(ToneClass(tone)); h.Class(Left[a]); h.Class(Width[b - a]); h.Close(Tag.I);
    }

    // "Mon: Evening 18:00 to 23:00, now 14:30": the colours say nothing that these words do not
    private void WriteWords(ref Html h, DayBarRow row, DayBarRow? before)
    {
        h.Open(Tag.Span); h.Class("sr-only"u8);
        if (row.Label is not null) { h.Text(row.Label); h.Text(": "); }
        var said = 0;
        if (before is not null)
            foreach (var s in before.Spans)
                if (s.To < s.From && s.To > 0) Say(ref h, s.Words, 0, s.To, ref said);
        foreach (var s in row.Spans) Say(ref h, s.Words, s.From, s.To, ref said);
        if (said == 0) h.T("daybar.empty");
        if (row.Today)
        {
            h.Text(", ");
            if (Now is { } now) h.T("daybar.now", ("time", Clock(now))); else h.T("daybar.today");
        }
        h.Close(Tag.Span);
    }

    private static void Say(ref Html h, string words, int from, int to, ref int said)
    {
        if (said++ > 0) h.Text(", ");
        h.T("daybar.span", ("words", words), ("from", Clock(from)), ("to", Clock(to)));
    }

    private void WriteLegend(ref Html h)
    {
        var entries = new List<(DayTone Tone, string Words)>();
        foreach (var row in _rows)
            foreach (var s in row.Spans)
            {
                var entry = (s.Tone, s.Kind ?? s.Words);
                if (!entries.Contains(entry)) entries.Add(entry);
            }
        h.Open(Tag.Div); h.Class("dbar-legend"u8);       // written also when empty: its line is kept, a day with and without spans has the same height
        foreach (var (tone, words) in entries)
        {
            h.Open(Tag.Span); h.Open(Tag.I); h.Class(ToneClass(tone)); h.Set(Attr.AriaHidden, "true"); h.Close(Tag.I); h.Text(words); h.Close(Tag.Span);
        }
        h.Close(Tag.Div);
    }

    private static string ToneClass(DayTone tone) => tone switch { DayTone.Info => "dbar-info", DayTone.Neutral => "dbar-neutral", DayTone.Warn => "dbar-warn", _ => "dbar-accent" };

    private static int StepOf(int minute) => (minute + Step / 2) / Step;

    private static string Clock(int minute) => (minute / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (minute % 60).ToString("00", CultureInfo.InvariantCulture);

    private static string[] Names(string prefix)
    {
        var names = new string[Steps + 1];
        for (var i = 0; i < names.Length; i++) names[i] = prefix + i.ToString(CultureInfo.InvariantCulture);
        return names;
    }
}
