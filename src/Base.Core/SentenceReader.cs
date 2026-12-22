using System.Globalization;
using System.Text.RegularExpressions;

namespace Base.Core;

/// <summary>
/// The one reader of a typed sentence (decision 932; lifted from To-Do's quick capture, with what Calendar's quick entry read): pure, German and English together, the day of "today" given.
/// It reads word by word; what it does not understand, what a switch turned off and what matches nothing stays in the title. The order: lists, priority, all day, repeat (its weekday names are not a day),
/// range and time, day, length, place; the first of each kind counts.
/// <para>
/// Day: today/heute, tomorrow/morgen, übermorgen / day after tomorrow (also with früh/morning, after which a bare hour is a time), weekday names full or short ("Do", "So", "Sun" only with a dot, or right before a time or a date), also after
/// nächsten/kommenden/next; <c>d.m.</c>, <c>d.m.yy</c>, <c>yyyy-mm-dd</c>, "24. Dezember", "Dec 31"; "in 3 Tagen", "in zwei Wochen". A date without a year is the next one not past; a weekday beside a date
/// goes with it ("Mi 24.12.").
/// Time: <c>18:00</c>, <c>18 Uhr</c>, <c>6pm</c>, "um 10.05", morgens/mittags/abends, "in the morning/evening", "at noon"; a range "14-15 Uhr", "10 bis 11:30", "7-9pm".
/// Repeat: täglich/daily ..., jährlich/yearly, "jeden Tag", "alle drei Wochen", "jede zweite Woche", "jeden Mo und Do", werktags, "jeden Monat am 1.", "jeden 2. Montag"
/// ("am 2. Montag im Monat" is no rule and no day).
/// </para>
/// </summary>
public static partial class SentenceReader
{
    private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(100);

    private static readonly string[][] Weekdays =
    [
        ["monday", "montag"], ["tuesday", "dienstag"], ["wednesday", "mittwoch"], ["thursday", "donnerstag"], ["friday", "freitag"], ["saturday", "samstag", "sonnabend"], ["sunday", "sonntag"],
    ];

    // short names that stand for a day on their own: "do", "so" and "sun" are words too, so they count only with a dot
    private static readonly string[][] ShortDays =
    [
        ["mo", "mo.", "mon", "mon."], ["di", "di.", "tue", "tue.", "tues"], ["mi", "mi.", "wed", "wed."], ["do.", "thu", "thu.", "thur", "thurs"],
        ["fr", "fr.", "fri", "fri."], ["sa", "sa.", "sat", "sat."], ["so.", "sun."],
    ];

    // the names of a repeat's weekdays by language: German after "jeden" (short "so", "do", "mi" included), English after "every" (so "every so often" is no Sunday rule)
    private static readonly string[][] WeekdayNamesDe =
    [
        ["montag", "mo"], ["dienstag", "di"], ["mittwoch", "mi"], ["donnerstag", "do"], ["freitag", "fr"], ["samstag", "sa"], ["sonntag", "so"],
    ];

    private static readonly string[][] WeekdayNamesEn =
    [
        ["monday", "mon"], ["tuesday", "tue", "tues"], ["wednesday", "wed"], ["thursday", "thu", "thur", "thurs"], ["friday", "fri"], ["saturday", "sat"], ["sunday", "sun"],
    ];

    private static readonly string[][] Months =
    [
        ["januar", "jänner", "january", "jan"], ["februar", "february", "feb"], ["märz", "maerz", "march", "mär", "mar"], ["april", "apr"], ["mai", "may"], ["juni", "june", "jun"],
        ["juli", "july", "jul"], ["august", "aug"], ["september", "sept", "sep"], ["oktober", "october", "okt", "oct"], ["november", "nov"], ["dezember", "december", "dez", "dec"],
    ];

    [GeneratedRegex(@"\G(\d{1,2})(?:([:.])(\d{2}))?(?:\s?(pm|uhr)|(am))?(?![\d:])\s*(?:-|–|—|bis|to|until|till)\s*(\d{1,2})(?:([:.])(\d{2}))?(?:\s?(pm|uhr)|(am))?(?=[,;]?(?:\s|$))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 100)]
    private static partial Regex RangeAt();

    private readonly record struct Word(string Text, int From)
    {
        public int To => From + Text.Length;
    }

    /// <summary>The words of one reading and which of them are taken.</summary>
    private sealed class State(Word[] words, string text)
    {
        public readonly Word[] Words = words;
        public readonly string Text = text;
        public readonly bool[] Used = new bool[words.Length];
        public readonly List<SentenceFind> Finds = [];

        public int Count => Words.Length;
        public bool Free(int i) => i >= 0 && i < Words.Length && !Used[i];
        public string At(int i) => i >= 0 && i < Words.Length ? Words[i].Text : "";
        public string Low(int i) => At(i).ToLowerInvariant();
        public string Bare(int i) => Low(i).TrimEnd(',', ';');

        public void Take(SentenceKind kind, int from, int count, string? list = null)
        {
            for (var k = 0; k < count; k++) Used[from + k] = true;
            Finds.Add(new(kind, Words[from].From, Words[from + count - 1].To - Words[from].From, list));
        }

        /// <summary>The index where a find starting at <paramref name="at"/> begins with the lead words before it.</summary>
        public int Lead(int at, IReadOnlyList<string> leads)
        {
            while (Free(at - 1) && leads.Contains(Low(at - 1), StringComparer.OrdinalIgnoreCase)) at--;
            return at;
        }
    }

    public static Sentence Read(string? text, DateOnly today, SentenceRules? rules = null)
    {
        rules ??= new();
        var t = text ?? "";
        if (t.Length > rules.MaxText) t = t[..rules.MaxText];
        var s = new State(Split(t), t);

        var picks = Lists(s, rules);
        var priority = rules.Priority ? Priority(s) : null;
        var allDay = rules.AllDay && AllDay(s);
        SentenceRepeat? repeat = null;
        DateOnly? repeatStart = null;
        if (rules.Repeat)
            for (var i = 0; i < s.Count && repeat is null; i++)
                if (s.Free(i) && Repeat(s, i, today) is { } r && (rules.Yearly || r.Repeat.Unit != SentenceUnit.Year))
                {
                    repeat = r.Repeat;
                    repeatStart = r.Start;
                    s.Take(SentenceKind.Repeat, i, r.Words);
                }
        var (start, end) = rules.Time ? Times(s, rules) : (null, null);
        DateOnly? day = null;
        if (rules.Day)
            for (var i = 0; i < s.Count && day is null; i++)
            {
                if (!s.Free(i) || AfterOrdinal(s, i) || OfTheMonth(s, i) || DayAt(s, i, today, rules) is not { } d) continue;
                day = d.Day;
                var from = s.Lead(i, rules.DayLeads);
                s.Take(SentenceKind.Day, from, i - from + d.Words);
                // "morgen früh 8": a bare hour of the morning, when nothing unread follows it ("morgen früh 6 Brote kaufen" is a count)
                var next = i + d.Words;
                if (d.DayPart && rules.Time && start is null && s.Free(next) && s.Bare(next) is { Length: > 0 and <= 2 } h
                    && int.TryParse(h, NumberStyles.None, CultureInfo.InvariantCulture, out var hour) && hour is >= 4 and <= 12 && !s.Free(next + 1))
                {
                    start = new TimeOnly(hour, 0);
                    s.Take(SentenceKind.Time, next, 1);
                }
            }
        day ??= repeatStart;
        if (rules.TimeMeansToday && start is not null && day is null && repeat is null) day = today;
        int? minutes = null;
        if (rules.Length && (!rules.LengthNeedsWhen || day is not null || start is not null || repeat is not null))
            for (var i = 0; i < s.Count && minutes is null; i++)
                if (s.Free(i) && Length(s, i, rules.MaxMinutes) is { } m)
                {
                    minutes = m.Minutes;
                    var from = s.Lead(i, rules.LengthLeads);
                    s.Take(SentenceKind.Length, from, i - from + m.Words);
                }
        var place = rules.Place ? Place(s) : null;

        var title = string.Join(' ', s.Words.Where((_, i) => !s.Used[i]).Select(w => w.Text));
        s.Finds.Sort((a, b) => a.From.CompareTo(b.From));
        return new(title, day, start, end, minutes, allDay, repeat, priority, place, picks, s.Finds);
    }

    private static Word[] Split(string text)
    {
        var words = new List<Word>();
        for (var i = 0; i < text.Length;)
        {
            if (text[i] is ' ' or '\t' or '\r' or '\n') { i++; continue; }
            var j = i;
            while (j < text.Length && text[j] is not (' ' or '\t' or '\r' or '\n')) j++;
            words.Add(new(text[i..j], i));
            i = j;
        }
        return [.. words];
    }

    // ----- lists -----

    private static List<SentencePick> Lists(State s, SentenceRules rules)
    {
        var picks = new List<SentencePick>();
        foreach (var list in rules.Lists)
        {
            // every name of the list, split once
            var names = list.Entries.SelectMany(e => e.Also.Prepend(e.Name).Select(n => (Entry: e, Parts: n.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries))))
                .Where(n => n.Parts.Length > 0).ToArray();
            var bare = list.Bare || list.Mark is null;
            for (var i = 0; i < s.Count; i++)
            {
                if (!list.Many && picks.Any(p => p.List == list.Key)) break;
                if (!s.Free(i)) continue;
                SentenceEntry? best = null;
                var length = 0;
                foreach (var (entry, parts) in names)
                {
                    if (parts.Length <= length || i + parts.Length > s.Count) continue;
                    var marked = list.Mark is { } mark && s.At(i).Length == parts[0].Length + 1 && s.At(i)[0] == mark;
                    if (!marked && !bare) continue;
                    var same = true;
                    for (var k = 0; same && k < parts.Length; k++)
                    {
                        var word = k == 0 && marked ? s.At(i)[1..] : s.At(i + k);
                        if (!marked && k == parts.Length - 1) word = word.TrimEnd(',', ';');
                        same = s.Free(i + k) && string.Equals(word, parts[k], StringComparison.OrdinalIgnoreCase);
                    }
                    if (same) { best = entry; length = parts.Length; }
                }
                if (best is null) continue;
                picks.RemoveAll(p => p.List == list.Key && p.Id == best.Id);
                picks.Add(new(list.Key, best.Id, best.Name));
                s.Take(SentenceKind.List, i, length, list.Key);
            }
        }
        return picks;
    }

    // ----- priority, all day, place -----

    private static int? Priority(State s)
    {
        for (var i = 0; i < s.Count; i++)
            if (s.Free(i) && s.At(i) is ['!', >= '1' and <= '3'])
            {
                s.Take(SentenceKind.Priority, i, 1);
                return s.At(i)[1] - '0';
            }
        return null;
    }

    private static bool AllDay(State s)
    {
        for (var i = 0; i < s.Count; i++)
        {
            if (!s.Free(i)) continue;
            var words = s.Bare(i) switch
            {
                "ganztägig" or "ganztaegig" or "allday" or "all-day" => 1,
                "all" when s.Free(i + 1) && s.Bare(i + 1) == "day" => 2,
                "ganzen" when s.Free(i + 1) && s.Bare(i + 1) == "tag" => 2,
                _ => 0,
            };
            if (words == 0) continue;
            s.Take(SentenceKind.AllDay, i, words);
            return true;
        }
        return false;
    }

    /// <summary>The words after "Ort:" or "in:" up to the next word something else took.</summary>
    private static string? Place(State s)
    {
        for (var i = 0; i < s.Count; i++)
        {
            if (!s.Free(i)) continue;
            var sign = s.Low(i).StartsWith("ort:", StringComparison.Ordinal) ? 4 : s.Low(i).StartsWith("in:", StringComparison.Ordinal) ? 3 : 0;
            if (sign == 0) continue;
            var parts = new List<string>();
            if (s.At(i).Length > sign) parts.Add(s.At(i)[sign..]);
            var last = i;
            while (s.Free(last + 1)) parts.Add(s.At(++last));
            var place = string.Join(' ', parts).Trim(' ', ',', ';');
            if (place.Length == 0) continue;
            s.Take(SentenceKind.Place, i, last - i + 1);
            return place;
        }
        return null;
    }

    // ----- repeat -----

    private static int WeekdayOf(string word, bool german)
    {
        var w = word.TrimEnd(',').ToLowerInvariant();
        var names = german ? WeekdayNamesDe : WeekdayNamesEn;
        for (var d = 0; d < 7; d++) if (Array.IndexOf(names[d], w) >= 0) return d;
        return -1;
    }

    private static SentenceUnit? UnitOf(string word) => word.TrimEnd(',', ';') switch
    {
        "tag" or "tage" or "tagen" or "day" or "days" => SentenceUnit.Day,
        "woche" or "wochen" or "week" or "weeks" => SentenceUnit.Week,
        "monat" or "monate" or "monaten" or "month" or "months" => SentenceUnit.Month,
        "jahr" or "jahre" or "jahren" or "year" or "years" => SentenceUnit.Year,
        _ => null,
    };

    private static int? Number(string word) => word switch
    {
        "ein" or "eine" or "einem" or "einen" or "einer" or "a" or "one" => 1,
        "zwei" or "two" => 2, "drei" or "three" => 3, "vier" or "four" => 4, "fünf" or "fuenf" or "five" => 5, "sechs" or "six" => 6,
        "sieben" or "seven" => 7, "acht" or "eight" => 8, "neun" or "nine" => 9, "zehn" or "ten" => 10, "elf" or "eleven" => 11, "zwölf" or "zwoelf" or "twelve" => 12,
        _ => word.Length is > 0 and <= 3 && int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null,
    };

    /// <summary>The repeat the words from <paramref name="at"/> on say, with how many words it takes; null when they say none.</summary>
    private static (SentenceRepeat Repeat, int Words, DateOnly? Start)? Repeat(State s, int at, DateOnly today)
    {
        bool Free(int k) => s.Free(at + k);
        var w0 = s.Bare(at);
        switch (w0)
        {
            case "täglich" or "taeglich" or "daily" or "everyday": return (new(SentenceUnit.Day, 1), 1, null);
            case "wöchentlich" or "woechentlich" or "weekly": return (new(SentenceUnit.Week, 1), 1, null);
            case "monatlich" or "monthly": return (new(SentenceUnit.Month, 1), 1, null);
            case "jährlich" or "jaehrlich" or "yearly" or "annually": return (new(SentenceUnit.Year, 1), 1, null);
            case "werktags" or "werktäglich" or "werktaeglich" or "workdays" or "weekdays": return (new(SentenceUnit.Week, 1, 31), 1, null);
        }
        if (w0 is not ("jeden" or "jede" or "jedes" or "alle" or "every") || !Free(1)) return null;
        var each = w0 is "jeden" or "jede" or "jedes" or "every";
        var w1 = s.Low(at + 1);
        var u1 = UnitOf(w1);
        if (each && w1.TrimEnd(',') is "werktag" or "workday" or "weekday") return (new(SentenceUnit.Week, 1, 31), 2, null);
        if (w0 is "jeden" or "every" && w1 is "monat" or "month" && Free(2) && s.Low(at + 2) is "am" or "on")
        {
            var k = 3;
            if (Free(k) && s.Low(at + k) == "the") k++;
            if (Free(k + 1) && OfTheMonth(s, at + k + 1)) return null;      // "jeden Monat am 2. Montag": the second Monday, not the 2nd
            if (Free(k) && MonthDay(s.At(at + k)) is { } dom && NextMonthDay(dom, today) is { } start) return (new(SentenceUnit.Month, 1, 0, dom), k + 1, start);
        }
        // "jeden Tag", "every week", "jedes Jahr": one unit in the singular
        if (each && w1.TrimEnd(',', ';') is "tag" or "day" or "woche" or "week" or "monat" or "month" or "jahr" or "year") return (new(u1!.Value, 1), 2, null);
        // "jede zweite Woche", "every other week"
        if (each && Free(2) && w1 is "zweite" or "zweiten" or "zweites" or "other" or "second" && UnitOf(s.Low(at + 2)) is { } other) return (new(other, 2), 3, null);
        if (w0 is "alle" or "every" && Free(2) && Number(w1) is { } n and >= 1 and <= 365 && w1 is not ("a" or "ein" or "eine" or "einem" or "einen" or "einer") && UnitOf(s.Low(at + 2)) is { } unit)
            return (new(unit, n), 3, null);
        // "jeden 2. Montag", "every other monday": every n weeks from the next such day; "... im Monat" and a second weekday are not this rule
        if (w0 is "jeden" or "every" && Free(2) && WeeksOf(w1, w0 is "jeden") is { } weeks && WeekdayOf(s.At(at + 2), w0 is "jeden") is var wd and >= 0
            && !OfTheMonth(s, at + 2) && !(Free(4) && s.Low(at + 3) is "und" or "and" or "&" && WeekdayOf(s.At(at + 4), w0 is "jeden") >= 0)
            && !(s.At(at + 2).EndsWith(',') && Free(3) && WeekdayOf(s.At(at + 3), w0 is "jeden") >= 0))
            return (new(SentenceUnit.Week, weeks), 3, Next(today, wd, false));
        if (w0 is "jeden" or "every")
        {
            // weekday names joined by "und", "and", "&" or a comma: "every mon and thu", "jeden Mo, Do und Sa"
            var bits = 0;
            var k = 1;
            var german = w0 is "jeden";
            while (Free(k) && WeekdayOf(s.At(at + k), german) is var d and >= 0)
            {
                bits |= 1 << d;
                var last = k;
                k++;
                if (Free(k) && s.Low(at + k) is "und" or "and" or "&" && Free(k + 1) && WeekdayOf(s.At(at + k + 1), german) >= 0) k++;
                else if (!s.At(at + last).EndsWith(',')) break;
            }
            if (bits != 0) return (new(SentenceUnit.Week, 1, bits), k, null);
        }
        return null;
    }

    /// <summary>The weeks between two such weekdays that the word after "jeden" / "every" says: "2." to "8." ("2nd" to "8th"), "zweiten", "second", "other"; null otherwise.</summary>
    private static int? WeeksOf(string word, bool german) =>
        (german ? word is "zweiten" : word is "second" or "other") ? 2 : MonthDay(word) is { } n and >= 2 and <= 8 ? n : null;

    /// <summary>True for a word that follows "every 2nd" / "jeden 2." and was not taken as a repeat: its weekday name is not a day either.</summary>
    private static bool AfterOrdinal(State s, int i) =>
        i >= 2 && s.Low(i - 2) is "jeden" or "jede" or "every" && (MonthDay(s.At(i - 1)) is not null || s.Low(i - 1) is "zweiten" or "second" or "other");

    /// <summary>True for a weekday followed by "im Monat" / "of the month", or after "am 2." / "on the 2nd": the n-th weekday of a month, which is no rule here.</summary>
    private static bool OfTheMonth(State s, int i)
    {
        string At(int k) => s.Low(k).TrimEnd(',', '.');
        if (WeekdayOf(s.At(i), true) < 0 && WeekdayOf(s.At(i), false) < 0) return false;
        if (i >= 2 && MonthDay(s.At(i - 1)) is <= 5 && At(i - 2) is "am" or "on" or "the") return true;
        return At(i + 1) is "im" or "des" && At(i + 2) is "monat" or "monats"
            || At(i + 1) is "of" && (At(i + 2) is "month" || At(i + 2) is "the" or "each" or "every" or "a" && At(i + 3) is "month");
    }

    /// <summary>The day of the month a word names: "1.", "15.", "1st", "2nd", "3rd", "4th" (1 to 31); null otherwise.</summary>
    private static int? MonthDay(string word)
    {
        var w = word.ToLowerInvariant().TrimEnd(',');
        var cut = 0;
        while (cut < w.Length && char.IsAsciiDigit(w[cut])) cut++;
        if (cut is 0 or > 2 || w[cut..] is not ("." or "st" or "nd" or "rd" or "th")) return null;
        var n = int.Parse(w[..cut], CultureInfo.InvariantCulture);
        return n is >= 1 and <= 31 ? n : null;
    }

    /// <summary>The next day (today included) that is the <paramref name="dom"/>-th of a month; a short month is skipped.</summary>
    private static DateOnly? NextMonthDay(int dom, DateOnly today)
    {
        for (var m = 0; m < 14; m++)
        {
            var first = new DateOnly(today.Year, today.Month, 1).AddMonths(m);
            if (dom <= DateTime.DaysInMonth(first.Year, first.Month) && new DateOnly(first.Year, first.Month, dom) is var d && d >= today) return d;
        }
        return null;
    }

    // ----- time -----

    private static (TimeOnly? Start, TimeOnly? End) Times(State s, SentenceRules rules)
    {
        if (rules.Range)
            for (var i = 0; i < s.Count; i++)
                if (s.Free(i) && Range(s, i, rules.TimeLeads) is { } r)
                {
                    var from = s.Lead(i, rules.TimeLeads);
                    s.Take(SentenceKind.Time, from, i - from + r.Words);
                    return (r.Start, r.End);
                }
        for (var i = 0; i < s.Count; i++)
            if (s.Free(i) && TimeAt(s, i, rules.TimeLeads) is { } t)
            {
                var from = s.Lead(i, rules.TimeLeads);
                s.Take(SentenceKind.Time, from, i - from + t.Words);
                return (t.Time, null);
            }
        // only when nothing says a time clearly: the "9" of "um 9"
        if (rules.BareHour)
            for (var i = 1; i < s.Count; i++)
                if (s.Free(i) && s.Lead(i, rules.TimeLeads) is var from && from < i && s.Bare(i) is { Length: <= 2 } h && !IsUnit(s.Bare(i + 1)) && Clock(h, "", "") is { } hour)
                {
                    s.Take(SentenceKind.Time, from, i - from + 1);
                    return (hour, null);
                }
        return (null, null);
    }

    /// <summary>A range from word <paramref name="at"/> on. At least one side says it is a time (minutes, "Uhr", am, pm); a bare side takes the other's am/pm when that keeps start before end.</summary>
    private static (TimeOnly Start, TimeOnly End, int Words)? Range(State s, int at, IReadOnlyList<string> leads)
    {
        if (!char.IsAsciiDigit(s.At(at)[0])) return null;
        var limit = at;
        while (s.Free(limit + 1) && limit - at < 6) limit++;
        Match m;
        try { m = RangeAt().Match(s.Text[..s.Words[limit].To], s.Words[at].From); }
        catch (RegexMatchTimeoutException) { return null; }
        if (!m.Success) return null;
        var words = 1;
        while (s.Words[at + words - 1].To < m.Index + m.Length) words++;
        // a dot between hour and minutes is a time only after a lead word ("um 14.30-15 Uhr"): without one it is a date or a version
        var led = s.Free(at - 1) && leads.Contains(s.Low(at - 1), StringComparer.OrdinalIgnoreCase);
        var s1 = (m.Groups[4].Value + m.Groups[5].Value).ToLowerInvariant();
        var s2 = (m.Groups[9].Value + m.Groups[10].Value).ToLowerInvariant();
        if (!led && s1 != "uhr" && s2 != "uhr" && (m.Groups[2].Value == "." || m.Groups[7].Value == ".")) return null;
        if (!m.Groups[2].Success && s1.Length == 0 && !m.Groups[7].Success && s2.Length == 0) return null;
        var a = Clock(m.Groups[1].Value, m.Groups[3].Value, s1.Length > 0 ? s1 : s2);
        var b = Clock(m.Groups[6].Value, m.Groups[8].Value, s2.Length > 0 ? s2 : s1);
        if (a is { } ta && b is { } tb && ta >= tb)
        {
            if (s1.Length == 0 && s2 is "am" or "pm" && Clock(m.Groups[1].Value, m.Groups[3].Value, s2 == "pm" ? "am" : "pm") is { } a2 && a2 < tb) a = a2;
            else if (s2.Length == 0 && s1 is "am" or "pm" && Clock(m.Groups[6].Value, m.Groups[8].Value, s1 == "pm" ? "am" : "pm") is { } b2 && b2 > ta) b = b2;
        }
        return a is { } from && b is { } to ? (from, to, words) : null;
    }

    private static TimeOnly? Clock(string hour, string minute, string suffix)
    {
        if (!int.TryParse(hour, NumberStyles.None, CultureInfo.InvariantCulture, out var h)) return null;
        var m = minute.Length > 0 && int.TryParse(minute, NumberStyles.None, CultureInfo.InvariantCulture, out var mm) ? mm : 0;
        if (suffix is "am" or "pm") { if (h is < 1 or > 12) return null; h = h % 12 + (suffix == "pm" ? 12 : 0); }
        return h <= 23 && m <= 59 ? new TimeOnly(h, m) : null;
    }

    /// <summary>The time of day the words from <paramref name="at"/> on say (the lead words stand before it), and how many words.</summary>
    private static (TimeOnly Time, int Words)? TimeAt(State s, int at, IReadOnlyList<string> leads)
    {
        switch (s.Bare(at))
        {
            case "morgens": return (new TimeOnly(8, 0), 1);
            case "mittags": return (new TimeOnly(12, 0), 1);
            case "abends": return (new TimeOnly(18, 0), 1);
        }
        if (s.Free(at + 1) && s.Free(at + 2) && s.Low(at) == "in" && s.Low(at + 1) == "the")
        {
            if (s.Bare(at + 2) == "morning") return (new TimeOnly(8, 0), 3);
            if (s.Bare(at + 2) == "evening") return (new TimeOnly(18, 0), 3);
        }
        if (s.Free(at + 1) && s.Low(at) == "at" && s.Bare(at + 1) == "noon") return (new TimeOnly(12, 0), 2);
        var led = s.Free(at - 1) && leads.Contains(s.Low(at - 1), StringComparer.OrdinalIgnoreCase);
        var skip = leads.Contains("@") && s.At(at).Length > 1 && s.At(at)[0] == '@' ? 1 : 0;
        return TimeCore(s, at, skip, led || skip > 0);
    }

    private static (TimeOnly Time, int Words)? TimeCore(State s, int at, int skip, bool led)
    {
        var w = s.Bare(at)[skip..];
        var cut = 0;
        while (cut < w.Length && (char.IsAsciiDigit(w[cut]) || w[cut] == ':' || led && w[cut] == '.' && cut is 1 or 2 && cut + 2 < w.Length && char.IsAsciiDigit(w[cut + 1]))) cut++;
        if (cut == 0) return null;
        var number = w[..cut].Replace('.', ':');
        var suffix = w[cut..];
        var words = 1;
        // a separate "am" is never the suffix: in German it is the preposition ("um 3 am Bahnhof"); "3am", "6 pm" and "6 Uhr" stay times
        if (suffix.Length == 0 && s.Free(at + 1) && s.Bare(at + 1) is "uhr" or "pm") { suffix = s.Bare(at + 1); words = 2; }
        if (suffix is not ("" or "uhr" or "am" or "pm")) return null;
        var parts = number.Split(':');
        if (parts.Length == 1 && (suffix.Length == 0 || parts[0].Length > 2)) return null;       // "18" alone is a number, not a time
        if (parts.Length > 2 || parts[0].Length is 0 or > 2 || parts.Length == 2 && parts[1].Length != 2) return null;
        return Clock(parts[0], parts.Length == 2 ? parts[1] : "", suffix) is { } time ? (time, words) : null;
    }

    // ----- day -----

    private static DateOnly Next(DateOnly today, int weekday, bool todayCounts)
    {
        var ahead = (weekday - ((int)today.DayOfWeek + 6) % 7 + 7) % 7;          // Monday 0 … Sunday 6
        return today.AddDays(ahead == 0 && !todayCounts ? 7 : ahead);
    }

    private static int? Weekday(string w)
    {
        for (var d = 0; d < 7; d++)
            if (Array.IndexOf(Weekdays[d], w) >= 0 || Array.IndexOf(ShortDays[d], w) >= 0) return d;
        return null;
    }

    /// <summary>
    /// The weekday word <paramref name="i"/> names. "Do", "So" and "Sun" are words too: without a dot they are a day only with a capital letter and right before a time ("Do 15 Uhr")
    /// or, for <paramref name="beforeDate"/>, before a date the caller has found; "Do the taxes" and "so um 10 Uhr" are none.
    /// </summary>
    private static int? DayName(State s, int i, bool beforeDate = false)
    {
        var w = s.Bare(i);
        if (Weekday(w) is { } day) return day;
        if (w is not ("do" or "so" or "sun") || !char.IsUpper(s.At(i)[0])) return null;
        return beforeDate || i + 1 < s.Count && s.Finds.Exists(f => f.Kind == SentenceKind.Time && f.From == s.Words[i + 1].From) ? Weekday(w + ".") : null;
    }

    private static int? MonthOf(string w)
    {
        var at = Array.FindIndex(Months, m => m.Contains(w));
        return at < 0 ? null : at + 1;
    }

    private static bool IsPartOfDay(string w) => w is "früh" or "frueh" or "vormittag" or "morning";

    private static bool IsUnit(string w) => w.TrimEnd('.') is "min" or "mins" or "minute" or "minuten" or "minutes" or "h" or "std" or "stunde" or "stunden" or "hour" or "hours" or "hr" or "hrs" or "uhr" or "pm";

    private static bool IsMeasure(string w) => IsUnit(w) || w.TrimEnd('.') is "am" or "€" or "euro" or "eur" or "$" or "%" or "prozent" or "percent" or "kg" or "g" or "km" or "m" or "l" or "liter";

    private readonly record struct Found(DateOnly Day, int Words, bool DayPart = false);

    /// <summary>The day the words from <paramref name="at"/> on say.</summary>
    private static Found? DayAt(State s, int at, DateOnly today, SentenceRules rules)
    {
        var w = s.Bare(at);
        var next = s.Free(at + 1) ? s.Bare(at + 1) : "";
        if (w is "today" or "heute")
            return IsPartOfDay(next) || next == "morgen" ? new(today, 2, true) : new(today, 1);          // "heute Morgen" is today, in the morning
        if (w is "tomorrow" or "tmrw" or "morgen")
            return IsPartOfDay(next) ? new(today.AddDays(1), 2, true) : new(today.AddDays(1), 1);
        if (w is "übermorgen" or "uebermorgen") return IsPartOfDay(next) ? new(today.AddDays(2), 2, true) : new(today.AddDays(2), 1);
        if (w == "day" && next == "after" && s.Free(at + 2) && s.Bare(at + 2) == "tomorrow") return new(today.AddDays(2), 3);
        if (w == "the" && next == "day" && s.Free(at + 2) && s.Bare(at + 2) == "after" && s.Free(at + 3) && s.Bare(at + 3) == "tomorrow") return new(today.AddDays(2), 4);
        if (w is "next" or "nächste" or "nächsten" or "nächstes" or "naechste" or "naechsten" or "kommende" or "kommenden")
            return next.Length > 0 && DayName(s, at + 1) is { } after ? new(Next(today, after, false), 2) : null;
        // "Mi 24.12.", "Freitag, den 24. Dezember": the date counts, the weekday beside it goes with it
        if (DayName(s, at, true) is not null)
        {
            var k = next is "den" or "the" ? at + 2 : at + 1;
            if (s.Free(k) && DateAt(s, k, today, rules) is { } date) return new(date.Day, k - at + date.Words);
        }
        if (DayName(s, at) is { } day) return new(Next(today, day, rules.TodayCounts), 1);
        if (w == "in" && Number(next) is { } n and >= 1 && s.Free(at + 2))
            return UnitOf(s.Low(at + 2).TrimEnd('.')) switch
            {
                SentenceUnit.Day => new(today.AddDays(n), 3),
                SentenceUnit.Week => new(today.AddDays(7 * n), 3),
                _ => null,
            };
        return DateAt(s, at, today, rules);
    }

    /// <summary>The date the words from <paramref name="at"/> on write out: <c>yyyy-MM-dd</c>, <c>d.m.</c>, "24. Dezember".</summary>
    private static Found? DateAt(State s, int at, DateOnly today, SentenceRules rules)
    {
        var w = s.Bare(at);
        if (w.Length == 10 && w[4] == '-' && w[7] == '-' && DateOnly.TryParseExact(w, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso)) return new(iso, 1);
        // "24.12" is a date only by option, and never a number with a unit ("1.5 hours") nor what stands after "um"
        if (rules.DateWithoutLastDot && w.Count(c => c == '.') == 1 && w[^1] != '.' && !rules.TimeLeads.Contains(s.Low(at - 1), StringComparer.OrdinalIgnoreCase) && !IsMeasure(s.Bare(at + 1))) w += ".";
        return Dotted(w, today) is { } dotted ? new(dotted, 1) : Named(s, at, today);
    }

    /// <summary><c>d.m.</c>, <c>d.m.yy</c>, <c>d.m.yyyy</c>.</summary>
    private static DateOnly? Dotted(string w, DateOnly today)
    {
        var parts = w.Split('.');
        if (parts.Length != 3 || parts[0].Length is 0 or > 2 || parts[1].Length is 0 or > 2 || parts[2].Length is not (0 or 2 or 4)
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var d) || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var m)) return null;
        var year = 0;
        if (parts[2].Length > 0 && !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out year)) return null;
        if (parts[2].Length == 2) year += 2000;
        return parts[2].Length == 4 && year < 2000 ? null : Date(year, m, d, today);
    }

    /// <summary>"24. Dezember", "24 December 2027", "Dec 31", "December 31st".</summary>
    private static Found? Named(State s, int at, DateOnly today)
    {
        static int? DayNumber(string w)
        {
            var cut = 0;
            while (cut < w.Length && char.IsAsciiDigit(w[cut])) cut++;
            return cut is 1 or 2 && w[cut..] is "" or "." or "st" or "nd" or "rd" or "th" ? int.Parse(w[..cut], CultureInfo.InvariantCulture) : null;
        }

        string Month(int i) => s.Free(i) ? s.Bare(i).TrimEnd('.') : "";
        int d, m, words;
        if (DayNumber(s.Bare(at)) is { } first)
        {
            var k = at + 1;
            if (s.Free(k) && s.Bare(k) == "of") k++;
            if (MonthOf(Month(k)) is not { } month) return null;
            (d, m, words) = (first, month, k - at + 1);
        }
        else
        {
            if (MonthOf(Month(at)) is not { } month || !s.Free(at + 1) || DayNumber(s.Bare(at + 1)) is not { } number || s.Bare(at + 2) == "am" || IsUnit(s.Bare(at + 2))) return null;
            (d, m, words) = (number, month, 2);
        }
        var year = 0;
        if (s.Free(at + words) && s.Bare(at + words) is { Length: 4 } y && int.TryParse(y, NumberStyles.None, CultureInfo.InvariantCulture, out var yy) && yy is >= 2000 and <= 2100)
        {
            year = yy;
            words++;
        }
        return Date(year, m, d, today) is { } date ? new(date, words) : null;
    }

    /// <summary>A date; year 0 is the next one that is not past (29.2. waits for the leap year). A date that does not exist is none.</summary>
    private static DateOnly? Date(int year, int month, int day, DateOnly today)
    {
        if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(2000, month)) return null;
        if (year != 0) return year is >= 2000 and <= 2100 && day <= DateTime.DaysInMonth(year, month) ? new DateOnly(year, month, day) : null;
        for (var y = today.Year; y < today.Year + 9; y++)
            if (day <= DateTime.DaysInMonth(y, month) && new DateOnly(y, month, day) is var date && date >= today) return date;
        return null;
    }

    // ----- length -----

    private static (int Minutes, int Words)? Length(State s, int at, int max)
    {
        var w = s.Bare(at).TrimEnd(',');
        var cut = 0;
        while (cut < w.Length && (char.IsAsciiDigit(w[cut]) || w[cut] is ',' or '.')) cut++;
        if (cut is 0 or > 6 || !char.IsAsciiDigit(w[0]) || !char.IsAsciiDigit(w[cut - 1])) return null;
        var suffix = w[cut..];
        var words = 1;
        if (suffix.Length == 0 && s.Free(at + 1)) { suffix = s.Low(at + 1).TrimEnd(',', '.'); words = 2; }
        var factor = suffix.TrimEnd('.') switch
        {
            "min" or "mins" or "minute" or "minuten" or "minutes" => 1,
            "h" or "std" or "stunde" or "stunden" or "hour" or "hours" or "hr" or "hrs" => 60,
            _ => 0,
        };
        if (factor == 0 || !decimal.TryParse(w[..cut].Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)) return null;
        var minutes = decimal.Round(value * factor, MidpointRounding.AwayFromZero);
        return minutes >= 1 && minutes <= max ? ((int)minutes, words) : null;
    }
}
