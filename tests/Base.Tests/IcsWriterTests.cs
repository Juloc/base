using System.Text;
using Base.Core.Ics;

namespace Base.Tests;

/// <summary>The writer of calendar files: folding, escaping, zones, and the round trip with the reader. All data is made up.</summary>
public class IcsWriterTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly IcsWriteOptions Options = new("-//Example//Test//EN", new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero)) { Method = "publish", Name = "Family, made up" };

    private static IcsEvent Event(string uid = "e@example.com", IcsTime? start = null, IcsTime? end = null) => new()
    {
        Uid = uid,
        Start = start ?? IcsTime.Zoned(new DateTime(2026, 3, 22, 8, 0, 0), Berlin),
        End = end ?? IcsTime.Zoned(new DateTime(2026, 3, 22, 9, 0, 0), Berlin),
    };

    private static List<string> Unfolded(string ics) => [.. ics.Replace("\r\n ", "").Split("\r\n")];

    [Fact]
    public void Lines_end_in_CRLF_and_are_folded_at_75_octets_without_splitting_a_character()
    {
        var emoji = char.ConvertFromUtf32(0x1F600);
        for (var lead = 60; lead < 76; lead++)
        {
            var summary = new string('a', lead) + emoji + emoji + "ü€ and the rest";
            var ics = IcsWriter.Write([Event() with { Summary = summary }], Options);
            Assert.DoesNotContain("\n", ics.Replace("\r\n", ""));
            var strict = new UTF8Encoding(false, throwOnInvalidBytes: true);
            foreach (var line in ics.Split("\r\n"))
                Assert.True(strict.GetByteCount(line) <= 75, line);            // throws for a lone half of a pair
            Assert.Equal(summary, Assert.Single(IcsReader.Read(ics, Berlin).Events).Summary);
        }
    }

    [Fact]
    public void Texts_are_escaped_and_cannot_add_lines_of_their_own()
    {
        var e = Event("a;b,c\r\nBEGIN:VEVENT") with
        {
            Summary = "A, B; C \\ D\r\nEND:VCALENDAR", Description = "one\r\ntwo\nthree", Location = "x\u0000y", Url = "https://example.com/\r\nX:1", Categories = ["a,b", "c"],
        };
        var ics = IcsWriter.Write([e], Options);
        var lines = Unfolded(ics);
        Assert.Single(lines, l => l == "BEGIN:VEVENT");
        Assert.Single(lines, l => l == "END:VCALENDAR");
        Assert.Contains("SUMMARY:A\\, B\\; C \\\\ D END:VCALENDAR", lines);
        Assert.Contains("DESCRIPTION:one\\ntwo\\nthree", lines);
        Assert.Contains("CATEGORIES:a\\,b,c", lines);
        var read = Assert.Single(IcsReader.Read(ics, Berlin).Events);
        Assert.Equal(("A, B; C \\ D END:VCALENDAR", "one\ntwo\nthree", "xy"), (read.Summary, read.Description, read.Location));
        Assert.Equal(["a,b", "c"], read.Categories);
    }

    [Fact]
    public void The_head_has_PRODID_method_and_name_and_every_event_a_stamp_and_a_UID()
    {
        var lines = Unfolded(IcsWriter.Write([Event(""), Event("")], Options));
        Assert.Equal(["BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Example//Test//EN", "CALSCALE:GREGORIAN", "METHOD:PUBLISH", "NAME:Family\\, made up", "X-WR-CALNAME:Family\\, made up"], lines.Take(7));
        Assert.Equal(2, lines.Count(l => l == "DTSTAMP:20261201T100000Z"));
        Assert.Equal(2, lines.Where(l => l.StartsWith("UID:noid-", StringComparison.Ordinal)).Distinct().Count());
    }

    [Fact]
    public void UTC_floating_date_and_zoned_times_are_written_in_their_kind()
    {
        var lines = Unfolded(IcsWriter.Write(
        [
            Event("u", IcsTime.Utc(new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.FromHours(1))), IcsTime.Utc(new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.FromHours(1)))),
            Event("f", IcsTime.Floating(new DateTime(2026, 3, 1, 8, 0, 0), Berlin), IcsTime.Floating(new DateTime(2026, 3, 1, 9, 0, 0), Berlin)),
            Event("d", IcsTime.Date(new DateOnly(2026, 12, 24), Berlin), IcsTime.Date(new DateOnly(2026, 12, 27), Berlin)),
            Event("z"),
        ], Options));
        Assert.Contains("DTSTART:20260301T070000Z", lines);
        Assert.Contains("DTSTART:20260301T080000", lines);
        Assert.Contains("DTSTART;VALUE=DATE:20261224", lines);
        Assert.Contains("DTEND;VALUE=DATE:20261227", lines);
        Assert.Contains("DTSTART;TZID=Europe/Berlin:20260322T080000", lines);
        Assert.Single(lines, l => l == "BEGIN:VTIMEZONE");
    }

    [Fact]
    public void The_VTIMEZONE_comes_from_the_zone_data_as_yearly_rules()
    {
        var lines = Unfolded(IcsWriter.Write([Event()], Options));
        var zone = lines.SkipWhile(l => l != "BEGIN:VTIMEZONE").TakeWhile(l => l != "END:VTIMEZONE").ToList();
        Assert.Equal(["BEGIN:VTIMEZONE", "TZID:Europe/Berlin",
            "BEGIN:DAYLIGHT", "DTSTART:20250330T020000", "RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU", "TZOFFSETFROM:+0100", "TZOFFSETTO:+0200", "END:DAYLIGHT",
            "BEGIN:STANDARD", "DTSTART:20251026T030000", "RRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU", "TZOFFSETFROM:+0200", "TZOFFSETTO:+0100", "END:STANDARD"], zone);
    }

    [Theory]
    [InlineData("Europe/Berlin")]
    [InlineData("America/New_York")]
    [InlineData("America/St_Johns")]
    [InlineData("Australia/Sydney")]
    [InlineData("Europe/Dublin")]
    [InlineData("Asia/Kolkata")]
    [InlineData("Africa/Casablanca")]
    [InlineData("Europe/Moscow")]
    public void A_reader_that_knows_only_the_VTIMEZONE_gets_the_same_offsets_or_is_told(string id)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(id);
        var ics = IcsWriter.Write([Event("z", IcsTime.Zoned(new DateTime(2026, 6, 1, 8, 0, 0), zone), IcsTime.Zoned(new DateTime(2026, 6, 1, 9, 0, 0), zone))], Options);
        // the same file under a name nobody knows: only the VTIMEZONE says what the times are
        var read = IcsReader.Read(ics.Replace(id, "Own Zone", StringComparison.Ordinal), TimeZoneInfo.Utc);
        var own = Assert.Single(read.Events).Start;
        if (own.ZoneUnknown) Assert.Equal("Africa/Casablanca", id);                  // changes with Ramadan: single changes, which this reader does not rebuild
        else
            foreach (var month in new[] { 1, 4, 7, 11 })
                Assert.Equal(zone.GetUtcOffset(new DateTime(2027, month, 15)), own.Zone.GetUtcOffset(new DateTime(2027, month, 15)));
    }

    [Fact]
    public void Old_and_new_rules_of_a_zone_are_written_change_by_change()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");          // new rules since 2007
        var lines = Unfolded(IcsWriter.Write([Event("o", IcsTime.Zoned(new DateTime(2005, 6, 1, 8, 0, 0), zone), IcsTime.Zoned(new DateTime(2008, 6, 1, 9, 0, 0), zone))], Options));
        Assert.Contains("DTSTART:20060402T020000", lines);
        Assert.Contains("DTSTART:20070311T020000", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("RRULE:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("FREQ=DAILY;UNTIL=20261231", "DTSTART;TZID=Europe/Berlin", "FREQ=DAILY;UNTIL=20261231T225959Z")]
    [InlineData("FREQ=DAILY;UNTIL=20261231T225959Z", "DTSTART;VALUE=DATE", "FREQ=DAILY;UNTIL=20261231")]
    [InlineData("FREQ=DAILY;COUNT=3", "DTSTART;TZID=Europe/Berlin", "FREQ=DAILY;COUNT=3")]
    public void UNTIL_is_written_in_the_kind_of_the_start(string rule, string start, string written)
    {
        var e = start.Contains("DATE", StringComparison.Ordinal) ? Event("u", IcsTime.Date(new DateOnly(2026, 1, 1), Berlin), IcsTime.Date(new DateOnly(2026, 1, 2), Berlin)) : Event();
        Assert.Contains("RRULE:" + written, Unfolded(IcsWriter.Write([e with { Rule = IcsRule.Parse(rule) }], Options)));
    }

    [Fact]
    public void What_the_reader_reads_and_the_writer_writes_is_the_same_again()
    {
        var series = Event("r@example.com") with
        {
            Sequence = 3, Summary = "Series, made up", Description = "Line one\nline; two", Location = "Example hall", Url = "https://example.com/x", Status = IcsStatus.Confirmed, Free = true,
            Class = IcsClass.Private, Categories = ["School", "Sport"], Rule = IcsRule.Parse("FREQ=WEEKLY;BYDAY=SU;COUNT=4"), AlarmMinutes = [15, -5, 0],
            ExDates = [IcsTime.Zoned(new DateTime(2026, 4, 5, 8, 0, 0), Berlin), IcsTime.Zoned(new DateTime(2026, 4, 12, 8, 0, 0), Berlin)],
            RDates = [IcsTime.Utc(new DateTimeOffset(2026, 5, 1, 6, 0, 0, TimeSpan.Zero))], LastModified = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero),
        };
        var changed = Event("r@example.com", IcsTime.Zoned(new DateTime(2026, 3, 29, 10, 0, 0), Berlin), IcsTime.Zoned(new DateTime(2026, 3, 29, 11, 0, 0), Berlin)) with
        {
            RecurrenceId = IcsTime.Zoned(new DateTime(2026, 3, 29, 8, 0, 0), Berlin), ThisAndFuture = true,
        };
        var holiday = Event("h@example.com", IcsTime.Date(new DateOnly(2026, 12, 24), Berlin), IcsTime.Date(new DateOnly(2026, 12, 27), Berlin)) with { Status = IcsStatus.Cancelled };
        var first = IcsWriter.Write([series, changed, holiday], Options);
        var read = IcsReader.Read(first, Berlin);
        Assert.Equal((0, "Family, made up", "PUBLISH"), (read.Skipped, read.Name, read.Method));
        Assert.Equal(first, IcsWriter.Write(read.Events, Options));
        var back = read.Events[0];
        Assert.Equal(series with { Categories = back.Categories, ExDates = back.ExDates, RDates = back.RDates, AlarmMinutes = back.AlarmMinutes, Rule = back.Rule }, back);
        Assert.Equal(series.Categories, back.Categories);
        Assert.Equal(series.ExDates, back.ExDates);
        Assert.Equal(series.RDates, back.RDates);
        Assert.Equal(series.AlarmMinutes, back.AlarmMinutes);
        Assert.Equal(series.Rule!.Text, back.Rule!.Text);
        Assert.Equal((changed.RecurrenceId, changed.ThisAndFuture, changed.Start), (read.Events[1].RecurrenceId, read.Events[1].ThisAndFuture, read.Events[1].Start));
        Assert.Equal(holiday, read.Events[2] with { Categories = holiday.Categories, ExDates = holiday.ExDates, RDates = holiday.RDates, AlarmMinutes = holiday.AlarmMinutes });
    }
}
