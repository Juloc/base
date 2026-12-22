using System.Diagnostics;
using System.Text;
using Base.Core.Ics;

namespace Base.Tests;

/// <summary>Calendar files come from outside: the reader keeps its limits, takes time in a straight line and never throws for what a file says.</summary>
public class IcsHostileTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static string Cal(string body) => "BEGIN:VCALENDAR\r\n" + body + "END:VCALENDAR\r\n";
    private static string Event(string lines) => "BEGIN:VEVENT\r\n" + lines + "END:VEVENT\r\n";
    private const string Start = "DTSTART:20261119T070000Z\r\n";

    private static IcsCalendar Quick(string text, IcsLimits? limits = null)
    {
        var watch = Stopwatch.StartNew();
        var read = IcsReader.Read(text, Berlin, limits);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), watch.Elapsed.ToString());
        return read;
    }

    [Theory]
    [InlineData("garbage without any colon")]
    [InlineData("SUMMARY;X=\"never closed:x")]
    [InlineData("BEGIN:VEVENT")]
    [InlineData("END:VEVENT")]
    [InlineData("BEGIN:NONSENSE")]
    public void A_hundred_thousand_broken_lines_take_well_under_a_second(string line)
    {
        var text = new StringBuilder("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\n");
        for (var i = 0; i < 100_000; i++) text.Append(line).Append("\r\n");
        var read = Quick(text.ToString());
        Assert.Empty(read.Events);
        Assert.True(read.Problems.Count <= 100);
    }

    [Fact]
    public void A_line_of_ten_megabytes_is_refused()
    {
        var text = Cal(Event(Start + "SUMMARY:" + new string('x', 10 * 1024 * 1024) + "\r\n") + Event("UID:ok\r\n" + Start));
        var whole = Quick(text);
        Assert.Equal(IcsCodes.TooLarge, whole.Refused);                       // over the size of a whole file
        Assert.Empty(whole.Events);
        var read = IcsReader.Read(text, Berlin, new IcsLimits { MaxBytes = 20 * 1024 * 1024 });
        Assert.Equal("ok", Assert.Single(read.Events).Uid);
        Assert.Equal(IcsCodes.LineTooLong, Assert.Single(read.Problems).Code);
        // folded into many short lines it is the same long line
        var folded = Cal(Event(Start + "SUMMARY:x\r\n" + string.Concat(Enumerable.Repeat(" 0123456789012345678901234567890123456789012345678901234567890123456789\r\n", 100_000))));
        Assert.Equal(IcsCodes.LineTooLong, Assert.Single(Quick(folded).Problems).Code);
    }

    [Fact]
    public void A_long_attachment_is_left_out_and_the_event_stays()
    {
        var read = Quick(Cal(Event(Start + "ATTACH;ENCODING=BASE64;VALUE=BINARY:" + new string('A', 200_000) + "\r\nX-ALT-DESC:" + new string('b', 100_000) + "\r\nSUMMARY:kept\r\n")));
        Assert.Equal("kept", Assert.Single(read.Events).Summary);
        Assert.Equal(0, read.Skipped);
    }

    [Fact]
    public async Task A_stream_over_the_limit_is_refused_without_reading_it_all()
    {
        var stream = new MemoryStream(new byte[1_000_000]);
        var read = await IcsReader.ReadAsync(stream, Berlin, new IcsLimits { MaxBytes = 1000 });
        Assert.Equal(IcsCodes.TooLarge, read.Refused);
        Assert.True(stream.Position < 100_000);
    }

    [Fact]
    public void Events_beyond_the_limit_are_counted()
    {
        var read = Quick(Cal(string.Concat(Enumerable.Range(0, 6000).Select(i => Event($"UID:e{i}\r\n{Start}")))));
        Assert.Equal(5000, read.Events.Count);
        Assert.Equal(1000, read.Skipped);
        Assert.Equal(100, read.Problems.Count);
        Assert.All(read.Problems, p => Assert.Equal(IcsCodes.TooManyEvents, p.Code));
    }

    [Fact]
    public void Properties_dates_and_texts_are_bounded()
    {
        var many = Quick(Cal(Event(Start + string.Concat(Enumerable.Repeat("CATEGORIES:a\r\n", 600)))));
        Assert.Equal(IcsCodes.TooManyProperties, Assert.Single(many.Problems).Code);
        var attendees = Quick(Cal(Event(Start + string.Concat(Enumerable.Repeat("ATTENDEE:mailto:a@example.com\r\n", 2000)))));
        Assert.Single(attendees.Events);                                       // lines the reader does not use do not count
        var dates = string.Join(',', Enumerable.Repeat("20261120T070000Z", 3000));
        var e = Assert.Single(Quick(Cal(Event(Start + "EXDATE:" + dates + "\r\nCATEGORIES:" + new string(',', 5000) + "x\r\nDESCRIPTION:" + new string('d', 20_000) + "\r\n"))).Events);
        Assert.Equal(1000, e.ExDates.Count);
        Assert.Equal(8000, e.Description!.Length);
    }

    [Fact]
    public void Control_and_turning_characters_go_and_an_emoji_is_not_cut_apart()
    {
        var e = Assert.Single(Quick(Cal(Event(Start + "SUMMARY:\u202Eevil\u202C\u2066\u200F\u0000\u001B\r\nLOCATION:a\tb\r\n"))).Events);
        Assert.Equal(("evil", "a b"), (e.Summary, e.Location));
        var emoji = char.ConvertFromUtf32(0x1F600);
        Assert.Equal(new string('a', 199), IcsText.Clean(new string('a', 199) + emoji + "tail", 200));
        Assert.Equal(emoji + "ok", IcsText.Clean(emoji + "ok", 200));
        Assert.Equal("e\u0301e\u0301", IcsText.Clean("e\u0301e\u0301", 4));
        Assert.Equal("e\u0301", IcsText.Clean("e\u0301e\u0301", 3));
        var family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";
        Assert.Equal(family, IcsText.Clean(family, 200));                      // the joiner stays
    }

    [Fact]
    public void Deep_and_open_components_and_many_zone_names_cost_little()
    {
        Assert.Empty(Quick(Cal(Event(string.Concat(Enumerable.Repeat("BEGIN:X\r\n", 100_000))))).Events);
        var open = Quick(Cal("BEGIN:VEVENT\r\n" + Start));
        Assert.Equal(IcsCodes.NotClosed, Assert.Single(open.Problems).Code);
        var zones = Quick(Cal(string.Concat(Enumerable.Range(0, 5000).Select(i => Event($"DTSTART;TZID=No/Zone{i}:20261119T070000\r\n")))));
        Assert.Equal(5000, zones.Events.Count);
        Assert.Equal(200, zones.UnknownZones.Count);
    }

    [Theory]
    [InlineData("TZOFFSETTO:+9999")]
    [InlineData("TZOFFSETTO:+1400")]
    [InlineData("RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=40MO")]
    [InlineData("DTSTART:99999999T999999")]
    public void A_nonsense_VTIMEZONE_falls_back(string line)
    {
        var zone = "BEGIN:VTIMEZONE\r\nTZID:Bad\r\nBEGIN:STANDARD\r\nDTSTART:19701025T030000\r\nTZOFFSETTO:-1400\r\nRRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU\r\nEND:STANDARD\r\n"
            + "BEGIN:DAYLIGHT\r\nDTSTART:19700329T020000\r\nRRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU\r\nTZOFFSETTO:+0200\r\n" + line + "\r\nEND:DAYLIGHT\r\nEND:VTIMEZONE\r\n";
        Assert.Single(Quick(Cal(zone + Event("DTSTART;TZID=Bad:20260701T080000\r\n"))).Events);
    }

    [Fact]
    public void Random_bytes_never_throw()
    {
        var random = new Random(1);
        string[] pieces = ["BEGIN:", "END:", "VEVENT", "VALARM", "VTIMEZONE", "STANDARD", "DTSTART", "DTEND", "DURATION", "RRULE", "EXDATE", "TRIGGER", "RECURRENCE-ID", "TZID", ":", ";", "=", ",", "\"", "\\", "\r\n", "\r\n ", "20261119", "99991231T235959Z", "00010101", "P99999W", "-", "PT", "FREQ=DAILY", "Europe/Berlin", "\u00e9"];
        for (var round = 0; round < 3000; round++)
        {
            var text = new StringBuilder("BEGIN:VEVENT\r\n");
            for (var i = 0; i < 60; i++) text.Append(pieces[random.Next(pieces.Length)]);
            text.Append("\r\nEND:VEVENT\r\n");
            IcsReader.Read(text.ToString(), Berlin);
        }
        foreach (var value in new[] { "00010101", "99991231", "19000101T000000", "22001231T235959Z" })
            foreach (var line in new[] { "DURATION:P100000D", "DURATION:-P100000D", "DTEND:99991231T235959Z", "RECURRENCE-ID:00010101T000000Z" })
                IcsReader.Read(Event($"DTSTART:{value}\r\n{line}\r\nBEGIN:VALARM\r\nTRIGGER:-P100000D\r\nEND:VALARM\r\n"), Berlin);
    }
}
