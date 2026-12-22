using System.Globalization;
using System.Text;

namespace Base.Ui;

/// <summary>
/// A day as a small inset tile, the lead of a row (decision 935): weekday, day, month. A day that is today or late is red, one within <see cref="SoonDays"/> is amber; the colour is never alone, a reader hears the whole date and the word
/// ("today", "overdue", "soon"). <see cref="Quiet"/> takes the tone away (a task that is done). The names are the <c>fmt.weekday</c> and <c>fmt.month</c> texts; no script.
/// </summary>
public sealed class DateTile(DateOnly day, DateOnly today) : IComponent
{
    /// <summary>Days ahead that count as soon.</summary>
    public int SoonDays { get; init; } = 2;

    /// <summary>No tone and no word: the day no longer presses.</summary>
    public bool Quiet { get; init; }

    public void Write(ref Html h)
    {
        var ahead = day.DayNumber - today.DayNumber;
        var word = Quiet ? null : ahead < 0 ? "datetile.late" : ahead == 0 ? "day.today" : ahead <= SoonDays ? "datetile.soon" : null;
        h.Open(Tag.Span); h.Class("datetile"u8);
        if (!Quiet && ahead <= 0) h.Class("due"u8); else if (!Quiet && ahead <= SoonDays) h.Class("soon"u8);
        h.Open(Tag.Span); h.Set(Attr.AriaHidden, "true");
        h.Open(Tag.Small); h.T("fmt.weekday." + (((int)day.DayOfWeek + 6) % 7 + 1).ToString(CultureInfo.InvariantCulture)); h.Close(Tag.Small);
        h.Open(Tag.B); h.Number(day.Day); h.Close(Tag.B);
        h.Open(Tag.Small); h.T("fmt.month." + day.Month.ToString(CultureInfo.InvariantCulture)); h.Close(Tag.Small);
        h.Close(Tag.Span);
        h.Open(Tag.Span); h.Class("sr-only"u8);
        DayWords.Long(ref h, day, today);
        if (word is not null) { h.Text(", "); h.T(word); }
        h.Close(Tag.Span);
        h.Close(Tag.Span);
    }
}

/// <summary>A day in full words ("Wednesday, January 6"), for what a reader hears; the year only when it is not this year.</summary>
internal static class DayWords
{
    public static void Long(ref Html h, DateOnly day, DateOnly today)
    {
        var weekday = Encoding.UTF8.GetString(h.Texts.Get("day.wd." + ((int)day.DayOfWeek).ToString(CultureInfo.InvariantCulture)));
        var month = Encoding.UTF8.GetString(h.Texts.Get("day.mon." + day.Month.ToString(CultureInfo.InvariantCulture)));
        var number = day.Day.ToString(CultureInfo.InvariantCulture);
        var key = day.Year == today.Year ? "day.format" : "day.format_year";
        h.T(key, ("weekday", weekday), ("day", number), ("month", month), ("year", day.Year.ToString(CultureInfo.InvariantCulture)));
    }
}
