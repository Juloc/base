using System.Globalization;

namespace Base.Ui;

public enum PeriodKind { Month, Quarter, Year, Week }

/// <summary>
/// A period of a kind (a month, a quarter, a year, a week) as the days it holds, both inside: the arithmetic of <c>periodOf()</c> of 0.x, as pure code. Whole periods only; a quarter is January to March and so on, a week is an ISO week
/// (Monday to Sunday). Days have no clock, so summer time cannot shift them.
/// </summary>
public readonly record struct Period(PeriodKind Kind, DateOnly From, DateOnly To)
{
    private static int Months(PeriodKind kind) => kind switch { PeriodKind.Year => 12, PeriodKind.Quarter => 3, _ => 1 };

    /// <summary>The period of this kind that holds <paramref name="day"/>, moved by <paramref name="step"/> whole periods (-1 the one before). Null when that lies before year 1 or after year 9999.</summary>
    public static Period? TryOf(PeriodKind kind, DateOnly day, int step = 0)
    {
        if (kind == PeriodKind.Week)
        {
            var monday = (long)day.DayNumber - ((int)day.DayOfWeek + 6) % 7 + (long)step * 7;
            return monday < 0 || monday + 6 > DateOnly.MaxValue.DayNumber ? null : new Period(kind, DateOnly.FromDayNumber((int)monday), DateOnly.FromDayNumber((int)monday + 6));
        }
        var months = Months(kind);
        var first = kind switch { PeriodKind.Year => 0, PeriodKind.Quarter => (day.Month - 1) / 3 * 3, _ => day.Month - 1 };
        var start = (long)day.Year * 12 + first + (long)step * months;                    // months counted from year 0
        var end = start + months - 1;
        if (start < 12 || end >= 10000L * 12) return null;
        var from = new DateOnly((int)(start / 12), (int)(start % 12) + 1, 1);
        var last = new DateOnly((int)(end / 12), (int)(end % 12) + 1, 1);
        return new Period(kind, from, new DateOnly(last.Year, last.Month, DateTime.DaysInMonth(last.Year, last.Month)));
    }

    /// <summary>The same as <see cref="TryOf"/> for a day and a step that are known to be in range.</summary>
    public static Period Of(PeriodKind kind, DateOnly day, int step = 0) =>
        TryOf(kind, day, step) ?? throw new ArgumentOutOfRangeException(nameof(step), "The period lies outside the years 1 to 9999.");

    /// <summary>The period <paramref name="n"/> whole periods away, or null when it lies outside the years 1 to 9999.</summary>
    public Period? TryStep(int n) => TryOf(Kind, From, n);

    /// <summary>
    /// The period of another kind to show when the person changes the kind: the one of that kind that holds the first day of the current one, and not past <paramref name="max"/> (the last day that may be
    /// reached, null for no limit): then the one that holds <paramref name="max"/>.
    /// </summary>
    public Period SwitchTo(PeriodKind kind, DateOnly? max = null)
    {
        var next = Of(kind, From);
        return max is { } m && next.From > m ? Of(kind, m) : next;
    }

    /// <summary>Whether the period one step on starts after <paramref name="max"/> (or does not exist), so it cannot be reached.</summary>
    public bool IsLast(DateOnly? max) => TryStep(1) is not { } next || (max is { } m && next.From > m);

    /// <summary>The kind as written in an address: <c>month</c>, <c>quarter</c>, <c>year</c> or <c>week</c>.</summary>
    public string KindName => Name(Kind);

    public static string Name(PeriodKind kind) => kind switch { PeriodKind.Year => "year", PeriodKind.Quarter => "quarter", PeriodKind.Week => "week", _ => "month" };

    public static PeriodKind? ParseKind(string? text) => text switch { "month" => PeriodKind.Month, "quarter" => PeriodKind.Quarter, "year" => PeriodKind.Year, "week" => PeriodKind.Week, _ => null };

    /// <summary>
    /// The period an address asks for: <paramref name="kind"/> and <paramref name="day"/> as <c>PeriodStepper</c> writes them. A kind or a day that is not valid (or not allowed in
    /// <paramref name="kinds"/>; a week only when <paramref name="kinds"/> names it or it is the fallback) is the default: <paramref name="fallback"/> and <paramref name="today"/>. A period after <paramref name="max"/> is the one that holds it.
    /// </summary>
    public static Period FromQuery(string? kind, string? day, DateOnly today, PeriodKind fallback = PeriodKind.Month, DateOnly? max = null, IReadOnlyList<PeriodKind>? kinds = null)
    {
        // a week is offered only where the page says so: a page that knows months, quarters and years must not be handed a week by its address
        var k = ParseKind(kind) is { } parsed && (kinds is null ? parsed != PeriodKind.Week || fallback == PeriodKind.Week : Contains(kinds, parsed)) ? parsed : fallback;
        var d = DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var got) ? got : today;
        if (max is { } m && d > m) d = m;
        return TryOf(k, d) ?? Of(k, today);     // the last days of the year 9999 have no whole week
    }

    internal static bool Contains(IReadOnlyList<PeriodKind> kinds, PeriodKind kind)
    {
        for (var i = 0; i < kinds.Count; i++) if (kinds[i] == kind) return true;
        return false;
    }
}

/// <summary>
/// ‹ Nov 2026 › (<c>periodStepper()</c> of 0.x): a period you step through with an arrow either side, its kind (month, quarter, year, week) chosen in a small menu on its name. The state is the page's address: each arrow and each
/// kind is a link to <c>path?kind=month&amp;day=2026-10-01</c> (the first day of the period; the names are <see cref="KindParam"/> and <see cref="DayParam"/>), and the page reads it with <see cref="Period.FromQuery"/>.
/// <see cref="Keep"/> carries the rest of the address (a filter, a search). <see cref="Max"/> is the last day that may be reached: a period that starts after it is not offered (the future of a report). The arrows are 44 px;
/// one that cannot be followed is a disabled button. With one kind the name is plain text. A week is opt-in (<c>Kinds = [PeriodKind.Week]</c>): "KW 52 · 21.12. – 27.12." (below 360 px "KW 52"), and a link to this week when another one is shown.
/// </summary>
public sealed class PeriodStepper(string path, Period current) : IComponent
{
    private static readonly string[] MonthKeys = ["period.m1", "period.m2", "period.m3", "period.m4", "period.m5", "period.m6", "period.m7", "period.m8", "period.m9", "period.m10", "period.m11", "period.m12"];
    private static readonly PeriodKind[] AllKinds = [PeriodKind.Month, PeriodKind.Quarter, PeriodKind.Year];

    public string KindParam { get; init; } = "kind";
    public string DayParam { get; init; } = "day";
    public IReadOnlyList<(string Name, string Value)> Keep { get; init; } = [];
    public IReadOnlyList<PeriodKind> Kinds { get; init; } = AllKinds;
    public DateOnly? Max { get; init; }

    /// <summary>How many days of a week the label names, from Monday (1 to 7; 5 for a working week). The period itself stays Monday to Sunday.</summary>
    public int WeekDays { get; init; } = 7;
    public string? LabelKey { get; init; }

    /// <summary>The address of a period: the path, the other parts of the address, then the kind and the first day.</summary>
    public static string Href(string path, IReadOnlyList<(string Name, string Value)> keep, string kindParam, string dayParam, Period period)
    {
        var sb = new System.Text.StringBuilder(path);
        sb.Append(path.Contains('?') ? '&' : '?');
        for (var i = 0; i < keep.Count; i++) sb.Append(Uri.EscapeDataString(keep[i].Name)).Append('=').Append(Uri.EscapeDataString(keep[i].Value)).Append('&');
        return sb.Append(kindParam).Append('=').Append(period.KindName).Append('&').Append(dayParam).Append('=').Append(period.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToString();
    }

    private static void DayMonth(ref Html h, DateOnly day) =>
        h.T("fmt.daymonth", ("day", day.Day.ToString(CultureInfo.InvariantCulture)),
            ("month", h.Texts.Get("fmt.daymonth_month").AsSpan().SequenceEqual("name"u8) ? h.Texts.Format.Months[day.Month - 1] : day.Month.ToString(CultureInfo.InvariantCulture)));

    private static void WriteWeekNumber(ref Html h, Period p)
    {
        var monday = p.From.ToDateTime(TimeOnly.MinValue);
        int week = ISOWeek.GetWeekOfYear(monday), year = ISOWeek.GetYear(monday);
        var now = TimeZoneInfo.ConvertTime(h.Context.Now, h.Context.Zone);
        // the year only when it is not this one (as the short date of the family does)
        if (year == ISOWeek.GetYear(now.DateTime)) h.T("fmt.week", ("week", week));
        else h.T("fmt.week_year", ("week", week), ("year", year));
    }

    private static void WriteWeek(ref Html h, Period p, int days)
    {
        h.Open(Tag.Span); h.Class("period-long"u8);
        WriteWeekNumber(ref h, p); h.Text(" · ");
        var last = p.From.AddDays(Math.Clamp(days, 1, 7) - 1);
        DayMonth(ref h, p.From); h.Text(" – "); DayMonth(ref h, last);
        h.Close(Tag.Span);
        h.Open(Tag.Span); h.Class("period-short"u8); WriteWeekNumber(ref h, p); h.Close(Tag.Span);
    }

    /// <summary>The name of a period in words, written straight: "Nov 2026", "Q4 2026", "2026", "KW 52 · 21.12. – 27.12.".</summary>
    public static void WriteLabel(ref Html h, Period p)
    {
        switch (p.Kind)
        {
            case PeriodKind.Week: WriteWeek(ref h, p, 7); break;
            case PeriodKind.Year: h.Number(p.From.Year); break;
            case PeriodKind.Quarter: h.T("period.quarter_short", ("q", (p.From.Month - 1) / 3 + 1), ("year", p.From.Year)); break;
            default: h.T(MonthKeys[p.From.Month - 1]); h.Text(" "); h.Number(p.From.Year); break;
        }
    }

    public void Write(ref Html h)
    {
        h.Use("c/Menu.js");
        h.Open(Tag.Div); h.Class("step"u8); h.Set(Attr.Role, "group"); h.AttrT(Attr.AriaLabel, LabelKey ?? "period.label");
        Arrow(ref h, current.TryStep(-1), "period.previous", Ic.Left);
        if (Kinds.Count > 1)
        {
            h.Open(Tag.BMenu);
            Menu.Begin(ref h, alignStart: true);
            h.Open(Tag.Summary); h.Class("period-name"u8); h.AttrT(Attr.AriaLabel, "period.choose"); h.AttrT(Attr.Title, "period.choose");
            h.Open(Tag.Span); h.Class("period-text"u8); Label(ref h); h.Close(Tag.Span);
            Icon.Write(ref h, Ic.Down);
            h.Close(Tag.Summary);
            h.Open(Tag.Div); h.Class("menu"u8);
            for (var i = 0; i < Kinds.Count; i++)
            {
                var kind = Kinds[i];
                var target = current.SwitchTo(kind, Max);
                h.Open(Tag.A); h.Class("menu-item"u8); h.Set(Attr.Href, Href(path, Keep, KindParam, DayParam, target)); if (kind == current.Kind) h.Set(Attr.AriaCurrent, "true");
                h.Open(Tag.Span); h.Class("grow"u8); h.T(KindKey(kind)); h.Close(Tag.Span);
                if (kind == current.Kind) Icon.Write(ref h, Ic.Check);
                h.Close(Tag.A);
            }
            h.Close(Tag.Div);
            h.Close(Tag.Details);
            h.Close(Tag.BMenu);
        }
        else { h.Open(Tag.Span); h.Class("period-name"u8); h.Open(Tag.Span); h.Class("period-text"u8); Label(ref h); h.Close(Tag.Span); h.Close(Tag.Span); }
        Arrow(ref h, current.IsLast(Max) ? null : current.TryStep(1), "period.next", Ic.Right);
        if (current.Kind == PeriodKind.Week) ThisWeek(ref h);
        h.Close(Tag.Div);
    }

    private void Label(ref Html h)
    {
        if (current.Kind == PeriodKind.Week) WriteWeek(ref h, current, WeekDays); else WriteLabel(ref h, current);
    }

    private void ThisWeek(ref Html h)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(h.Context.Now, h.Context.Zone).DateTime);
        if (Max is { } max && today > max) today = max;
        if (Period.TryOf(PeriodKind.Week, today) is not { } now || now.From == current.From) return;
        h.Open(Tag.A); h.Class("btn"u8); h.Class("sm"u8); h.Class("period-now"u8); h.Set(Attr.Href, Href(path, Keep, KindParam, DayParam, now)); h.T("fmt.this_week"); h.Close(Tag.A);
    }

    private static string KindKey(PeriodKind kind) => kind switch { PeriodKind.Week => "period.week", PeriodKind.Year => "period.year", PeriodKind.Quarter => "period.quarter", _ => "period.month" };

    private void Arrow(ref Html h, Period? target, string labelKey, string icon)
    {
        if (target is { } p) { h.Open(Tag.A); h.Class("btn"u8); h.Class("ghost"u8); h.Class("icon-only"u8); h.Set(Attr.Href, Href(path, Keep, KindParam, DayParam, p)); }
        else { h.Open(Tag.Button); h.Class("btn"u8); h.Class("ghost"u8); h.Class("icon-only"u8); h.Set(Attr.Type, "button"); h.Flag(Attr.Disabled); }
        h.AttrT(Attr.AriaLabel, labelKey); h.AttrT(Attr.Title, labelKey);
        Icon.Write(ref h, icon);
        h.Close(target is null ? Tag.Button : Tag.A);
    }
}
