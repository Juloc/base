using System.Diagnostics;
using Base.Core;

namespace Base.Tests;

/// <summary>What the base's reader adds to the two readers it was made from: switches, places in the text, names in lists, the new words and hostile text. "Today" is Monday 2026-12-07.</summary>
public class SentenceReaderTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);

    private static readonly SentenceEntry Bef1 = new(Guid.Parse("00000000-0000-0000-0000-0000000000d1"), "BEF I") { Also = ["bef1"] };
    private static readonly SentenceEntry Bef2 = new(Guid.Parse("00000000-0000-0000-0000-0000000000d2"), "BEF II") { Also = ["bef2", "Musik"] };
    private static readonly SentenceEntry Maths = new(Guid.Parse("00000000-0000-0000-0000-0000000000d3"), "Mathematik") { Also = ["Mathe"] };

    private static readonly SentenceRules School = new() { DayLeads = ["am", "bis", "zum"], Lists = [new("subject", [Bef1, Bef2, Maths]) { Mark = '#', Bare = true }] };

    private static Sentence Read(string text, SentenceRules? rules = null) => SentenceReader.Read(text, Today, rules ?? School);

    [Theory]
    [InlineData("Arbeitsblatt BHF bis Mittwoch", "Arbeitsblatt BHF", null)]
    [InlineData("Blatt BEF II bis Mittwoch", "Blatt", "BEF II")]
    [InlineData("Blatt bef i, bis Mittwoch", "Blatt", "BEF I")]
    [InlineData("Blatt #BEF II bis Mittwoch", "Blatt", "BEF II")]
    [InlineData("Lied Musik", "Lied", "BEF II")]
    [InlineData("Mathe lernen", "lernen", "Mathematik")]
    [InlineData("Mathearbeit und Musikschule BEFII", "Mathearbeit und Musikschule BEFII", null)]          // names inside words are no names
    [InlineData("BEF III lesen", "BEF III lesen", null)]
    public void A_name_is_found_as_whole_words_and_the_longest_wins(string text, string title, string? subject)
    {
        var s = Read(text);
        Assert.Equal(title, s.Title);
        Assert.Equal(subject, s.Pick("subject")?.Name);
    }

    [Fact]
    public void A_name_that_begins_another_yields_to_the_longer_one_and_a_mark_is_needed_where_bare_is_not_allowed()
    {
        SentenceList list = new("s", [new(Guid.NewGuid(), "BEF"), new(Guid.NewGuid(), "BEF Spezial")]) { Bare = true };
        Assert.Equal("BEF Spezial", Read("BEF Spezial heute", new() { Lists = [list] }).Pick("s")!.Name);
        var marked = new SentenceRules { Lists = [new("s", [Maths]) { Mark = '#' }] };
        Assert.Null(Read("Mathe lernen", marked).Pick("s"));
        Assert.NotNull(Read("#Mathe lernen", marked).Pick("s"));
    }

    [Theory]
    [InlineData("Abgabe in zwei Wochen", 14)]
    [InlineData("Abgabe in einer Woche", 7)]
    [InlineData("Abgabe in 3 Tagen", 3)]
    [InlineData("Abgabe in 3 days", 3)]
    [InlineData("Abgabe in a week", 7)]
    [InlineData("Abgabe übermorgen", 2)]
    [InlineData("Abgabe day after tomorrow", 2)]
    [InlineData("Abgabe the day after tomorrow", 2)]
    [InlineData("Abgabe nächsten Montag", 7)]
    [InlineData("Abgabe kommenden Freitag", 4)]
    public void Days_said_from_today(string text, int days)
    {
        var s = Read(text);
        Assert.Equal(("Abgabe", (DateOnly?)Today.AddDays(days)), (s.Title, s.Day));
    }

    [Theory]
    [InlineData("Abgabe 24. Dezember", "2026-12-24")]
    [InlineData("Abgabe Dec 31", "2026-12-31")]
    [InlineData("Abgabe 1st of May", "2027-05-01")]
    [InlineData("Abgabe 5. Januar", "2027-01-05")]
    [InlineData("Abgabe 24.12.27", "2027-12-24")]
    public void Dates(string text, string day)
    {
        var s = Read(text);
        Assert.Equal(("Abgabe", day), (s.Title, s.Day?.ToString("yyyy-MM-dd")));
    }

    // Calendar's rules, and the plain ones where a point is no option. Today is Monday 7 December 2026.
    private static readonly SentenceRules Loose = new() { TodayCounts = true, BareHour = true, DateWithoutLastDot = true, LengthNeedsWhen = true, Priority = false, DayLeads = ["am", "on", "den", "bis"], TimeLeads = ["um", "at", "ab", "von", "from", "@"] };

    [Theory]
    [InlineData("Zahnarzt Do 15 Uhr", "Zahnarzt", "2026-12-10", "15:00")]
    [InlineData("Zahnarzt Do, 15 Uhr", "Zahnarzt", "2026-12-10", "15:00")]
    [InlineData("So 10 Uhr Brunch", "Brunch", "2026-12-13", "10:00")]
    [InlineData("Brunch Sun 10am", "Brunch", "2026-12-13", "10:00")]
    [InlineData("Do um 14:30 Arzt", "Arzt", "2026-12-10", "14:30")]
    [InlineData("Arzt nächsten Do 15 Uhr", "Arzt", "2026-12-10", "15:00")]
    [InlineData("Do the taxes", "Do the taxes", null, null)]
    [InlineData("Do 3 loads of laundry", "Do 3 loads of laundry", null, null)]
    [InlineData("Treffen so um 10 Uhr", "Treffen so", null, "10:00")]
    [InlineData("so spät", "so spät", null, null)]
    public void Do_So_and_Sun_are_days_with_a_capital_right_before_a_time(string text, string title, string? day, string? time)
    {
        foreach (var rules in new[] { new SentenceRules(), Loose })
        {
            var s = Read(text, rules);
            Assert.Equal((title, day, time), (s.Title, s.Day?.ToString("yyyy-MM-dd"), s.Start?.ToString("HH:mm")));
        }
    }

    [Theory]
    [InlineData("Mi 24.12. Arzt", "Arzt", "2026-12-24")]
    [InlineData("Arzt Do 24.12. 15 Uhr", "Arzt", "2026-12-24")]
    [InlineData("Arzt Freitag, den 18. Dezember", "Arzt", "2026-12-18")]
    [InlineData("Arzt am Mittwoch 16.12.", "Arzt", "2026-12-16")]
    [InlineData("Arzt Montag 30min", "Arzt", "2026-12-14")]
    public void A_date_beside_a_weekday_counts(string text, string title, string day)
    {
        var s = Read(text, new());
        Assert.Equal((title, day), (s.Title, s.Day?.ToString("yyyy-MM-dd")));
    }

    [Theory]
    [InlineData("Party 24.12", "Party", "2026-12-24", null)]
    [InlineData("Party 24.12 19 Uhr", "Party", "2026-12-24", "19:00")]
    [InlineData("Party Do 24.12", "Party", "2026-12-24", null)]
    [InlineData("um 10.05 Zug", "Zug", null, "10:05")]
    [InlineData("Plan 1.5 hours of reading", "Plan 1.5 hours of reading", null, null)]
    [InlineData("Miete 10.12 €", "Miete 10.12 €", null, null)]
    [InlineData("Zug 14.30 Uhr", "Zug 14.30 Uhr", null, null)]
    [InlineData("Do um 9 Arzt", "Arzt", "2026-12-10", "09:00")]
    [InlineData("Arzt um 9, Karte mitnehmen", "Arzt Karte mitnehmen", null, "09:00")]
    [InlineData("ab 5 Personen Essen 18 Uhr", "ab 5 Personen Essen", null, "18:00")]
    public void A_date_without_its_last_dot_and_a_bare_hour_are_options(string text, string title, string? day, string? time)
    {
        var s = Read(text, Loose);
        Assert.Equal((title, day, time), (s.Title, s.Day?.ToString("yyyy-MM-dd"), s.Start?.ToString("HH:mm")));
    }

    [Theory]
    [InlineData("Laufen morgen früh 8", "Laufen", 1, "08:00")]
    [InlineData("Laufen übermorgen früh 8", "Laufen", 2, "08:00")]
    [InlineData("übermorgen früh laufen", "laufen", 2, null)]
    [InlineData("morgen früh 8 !1", "", 1, "08:00")]
    [InlineData("morgen früh 6 Brote kaufen", "6 Brote kaufen", 1, null)]
    [InlineData("heute morgen 2", "2", 0, null)]
    public void A_number_after_the_morning_is_an_hour_only_when_nothing_unread_follows(string text, string title, int days, string? time)
    {
        var s = Read(text, new());
        Assert.Equal((title, (DateOnly?)Today.AddDays(days), time), (s.Title, s.Day, s.Start?.ToString("HH:mm")));
    }

    [Theory]
    [InlineData("Dec 3 min", "Dec", 3)]
    [InlineData("Mai 3 Stunden lernen", "Mai lernen", 180)]
    public void A_month_name_does_not_take_the_number_of_a_length(string text, string title, int minutes)
    {
        var s = Read(text, new());
        Assert.Equal((title, (DateOnly?)null, (int?)minutes), (s.Title, s.Day, s.Minutes));
    }

    [Theory]
    [InlineData("Blumen every other day")]
    [InlineData("Blumen jeden zweiten Tag")]
    public void Every_second_day_is_a_repeat(string text)
    {
        var s = Read(text, new());
        Assert.Equal(("Blumen", new SentenceRepeat(SentenceUnit.Day, 2)), (s.Title, s.Repeat));
    }

    [Theory]
    [InlineData("Kapitel 3.4 lesen")]
    [InlineData("Treffen um 9")]
    public void Both_are_off_without_the_option(string text) => Assert.True(Read(text, new()).OnlyTitle);

    [Fact]
    public void A_weekday_on_that_weekday_is_an_option()
    {
        Assert.Equal(Today.AddDays(7), Read("x Montag", new()).Day);
        Assert.Equal(Today, Read("x Montag", new() { TodayCounts = true }).Day);
        Assert.Equal(Today.AddDays(7), Read("x next monday", new() { TodayCounts = true }).Day);
    }

    [Fact]
    public void Nothing_is_filled_in()
    {
        var s = Read("Call 18:00", new());
        Assert.Equal(((DateOnly?)null, (TimeOnly?)new TimeOnly(18, 0), (TimeOnly?)null, (int?)null, false), (s.Day, s.Start, s.End, s.Minutes, s.AllDay));
        var repeat = Read("jeden Montag", new());
        Assert.Equal(((DateOnly?)null, new SentenceRepeat(SentenceUnit.Week, 1, 1)), (repeat.Day, repeat.Repeat));
    }

    [Theory]
    [InlineData("x jährlich", SentenceUnit.Year, 1)]
    [InlineData("x every year", SentenceUnit.Year, 1)]
    [InlineData("x alle drei Wochen", SentenceUnit.Week, 3)]
    [InlineData("x alle vier Jahre", SentenceUnit.Year, 4)]
    [InlineData("x jede zweite Woche", SentenceUnit.Week, 2)]
    [InlineData("x every other week", SentenceUnit.Week, 2)]
    public void More_repeats(string text, SentenceUnit unit, int every)
    {
        var s = Read(text, new());
        Assert.Equal(("x", new SentenceRepeat(unit, every)), (s.Title, s.Repeat));
    }

    [Fact]
    public void A_place_needs_a_sign_and_a_switch()
    {
        var on = new SentenceRules { Place = true };
        var s = Read("Probe Ort: Alte Aula morgen", on);
        Assert.Equal(("Probe", "Alte Aula", (DateOnly?)Today.AddDays(1)), (s.Title, s.Place, s.Day));
        Assert.Equal("Aula", Read("Probe in:Aula", on).Place);
        Assert.Null(Read("Probe in Aula", on).Place);
        Assert.Equal("Probe Ort: Aula", Read("Probe Ort: Aula", new()).Title);
    }

    [Theory]
    [InlineData("morgen")]
    [InlineData("18:00")]
    [InlineData("14-15 Uhr")]
    [InlineData("jeden Tag")]
    [InlineData("30 min")]
    [InlineData("!1")]
    [InlineData("ganztägig")]
    [InlineData("Ort: Aula")]
    [InlineData("#Mathe")]
    public void A_kind_that_is_off_stays_in_the_title(string words)
    {
        var off = new SentenceRules { Day = false, Time = false, Repeat = false, Length = false, Priority = false, AllDay = false };
        var s = Read("Sport " + words, off);
        Assert.Equal("Sport " + words, s.Title);
        Assert.True(s.OnlyTitle);
    }

    [Fact]
    public void Range_off_leaves_the_range_in_the_title() => Assert.Equal("x 14-15 Uhr", Read("x 14-15 Uhr", new() { Range = false }).Title);

    [Fact]
    public void Each_find_says_where_it_stands()
    {
        var text = "  Blatt  BEF II bis zum Freitag um 14 Uhr !2 30 min";
        var s = Read(text);
        Assert.Equal(
            [(SentenceKind.List, "BEF II"), (SentenceKind.Day, "bis zum Freitag"), (SentenceKind.Time, "um 14 Uhr"), (SentenceKind.Priority, "!2"), (SentenceKind.Length, "30 min")],
            s.Finds.Select(f => (f.Kind, text.Substring(f.From, f.Length))));
        Assert.Equal("subject", s.Finds[0].List);
        var range = "Probe von 9 bis 10 Uhr";
        var find = Read(range, new() { TimeLeads = ["von"] }).Finds.Single();
        Assert.Equal("von 9 bis 10 Uhr", range.Substring(find.From, find.Length));
    }

    [Fact]
    public void Text_beyond_the_limit_is_cut_and_hostile_text_neither_hangs_nor_throws()
    {
        Assert.Equal(300, Read(new string('a', 5000), new()).Title.Length);
        string[] bits = ["1", "-", ".", ":", " ", "12", "99", "bis", "to", "am", "pm", "uhr", "in", "every", "jeden", "alle", "!", "#", "@", "day", "the", "2.", "ort:", "Dec", "31", "im", "Monat", "h", ",", "\n", "+", "0000", "Fr"];
        var random = new Random(1);
        var rules = School with { Place = true, TimeLeads = ["um", "at", "@"], MaxText = 2000, TodayCounts = true };
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 3000; i++)
            _ = Read(string.Concat(Enumerable.Range(0, random.Next(60)).Select(_ => bits[random.Next(bits.Length)])), rules);
        _ = Read(string.Concat(Enumerable.Repeat("1.1.1.1.1.1. 12:12-12:12-", 100)), rules);
        _ = Read(string.Concat(Enumerable.Repeat("12 - ", 400)), rules);
        _ = Read(string.Concat(Enumerable.Repeat("jeden Mo, ", 200)), rules);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), watch.Elapsed.ToString());
    }
}
