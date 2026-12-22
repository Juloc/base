using System.Globalization;
using Base.Core;

namespace Base.Tests.SentencesCalendar;

// What Calendar writes around the base's SentenceReader: its options and its own defaults (all day, 60 minutes, the first day of a weekly repeat, the rule text). The tests beside it are Calendar's own, unchanged.

public sealed record QuickResult(string Title, DateOnly? Day, TimeOnly? Start, TimeOnly? End, bool AllDay, string? Recur)
{
    public bool Recognised => Day is not null || Start is not null || AllDay || Recur is not null;
}

public static class QuickEntry
{
    public const int MaxLine = 300, DefaultMinutes = 60;

    public static readonly SentenceRules Rules = new()
    {
        TodayCounts = true, BareHour = true, DateWithoutLastDot = true, LengthNeedsWhen = true, MaxMinutes = 24 * 60 - 1, MaxText = MaxLine, Priority = false,
        DayLeads = ["am", "on", "den", "bis", "next"], TimeLeads = ["um", "at", "ab", "von", "from", "@"], LengthLeads = ["für", "fuer", "for", "dauer"],
    };

    public static QuickResult Parse(string? line, DateOnly today)
    {
        var got = SentenceReader.Read(line?.Trim(), today, Rules);
        var (day, start, end) = (got.Day, got.Start, got.End);
        string? recur = null;
        if (got.Repeat is { } r)
        {
            var days = Enumerable.Range(0, 7).Where(d => (r.Weekdays & (1 << d)) != 0).ToArray();
            recur = "FREQ=" + r.Unit switch { SentenceUnit.Day => "DAILY", SentenceUnit.Week => "WEEKLY", SentenceUnit.Month => "MONTHLY", _ => "YEARLY" }
                + (r.Every > 1 ? ";INTERVAL=" + r.Every.ToString(CultureInfo.InvariantCulture) : "")
                + (days.Length > 0 ? ";BYDAY=" + string.Join(',', days.Select(d => new[] { "MO", "TU", "WE", "TH", "FR", "SA", "SU" }[d])) : "");
            // a weekly repeat on named days starts on the next of them (today counts)
            if (day is null && days.Length > 0) day = days.Select(d => today.AddDays((d - ((int)today.DayOfWeek + 6) % 7 + 7) % 7)).Min();
        }
        var allDay = start is null ? got.AllDay || day is not null || recur is not null : got.AllDay;
        if (allDay) { start = null; end = null; }
        else if (start is { } st)
        {
            if (end is null)
            {
                var e = st.AddMinutes(Math.Clamp(got.Minutes ?? DefaultMinutes, 1, 24 * 60 - 1));
                end = e > st ? e : new TimeOnly(23, 59);          // an entry stays on its day
            }
            if (end <= start) end = new TimeOnly(23, 59);
        }
        return new(got.Title.Trim(' ', ',', ';', '-', '–', '—', ':'), day, start, end, allDay, recur);
    }
}
