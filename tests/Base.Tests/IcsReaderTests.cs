using Base.Core.Ics;

namespace Base.Tests;

/// <summary>The reader of calendar files. The cases of the two readers it replaces (the calendar app's feeds, the school app's timetable) are all here, except the ones that expand a rule into dates. All data is made up.</summary>
public class IcsReaderTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private static string Cal(params string[] events) => "BEGIN:VCALENDAR\r\nVERSION:2.0\r\n" + string.Concat(events) + "END:VCALENDAR\r\n";
    private static string Event(params string[] lines) => "BEGIN:VEVENT\r\n" + string.Concat(lines.Select(l => l + "\r\n")) + "END:VEVENT\r\n";
    private static IcsCalendar Read(params string[] events) => IcsReader.Read(Cal(events), Berlin);
    private static IcsEvent One(params string[] lines) => Assert.Single(Read(Event(lines)).Events);
    private static DateTimeOffset Utc(int y, int m, int d, int h = 0, int min = 0) => new(y, m, d, h, min, 0, TimeSpan.Zero);

    [Fact]
    public void A_date_event_folded_lines_escapes_and_control_characters()
    {
        var e = One("UID:u1@example.com", "SUMMARY:School holidays\\, part one\\; made\r\n  up\u0007", "DTSTART;VALUE=DATE:20261210", "DTEND;VALUE=DATE:20261217");
        Assert.Equal("School holidays, part one; made up", e.Summary);
        Assert.True(e.AllDay);
        Assert.Equal(new DateTime(2026, 12, 10), e.Start.Local);
        Assert.Equal(new DateTime(2026, 12, 17), e.End.Local);                 // several days, the end is the day after
    }

    [Fact]
    public void Folded_and_escaped_description_keeps_its_line_breaks_with_LF_alone_too()
    {
        var text = "BEGIN:VCALENDAR\nBEGIN:VEVENT\nUID:f\nDTSTART:20261119T070000Z\nDTEND:20261119T074500Z\nSUMMARY:Klassenarbeit\\,\n  Mathe\nDESCRIPTION:Erste Zeile\\nzweite\n\t Zeile mit Leerzeichen\\; und \\\\ Rest\nEND:VEVENT\nEND:VCALENDAR\n";
        foreach (var file in new[] { text, text.Replace("\n", "\r\n") })
        {
            var e = Assert.Single(IcsReader.Read(file, Berlin).Events);
            Assert.Equal("Klassenarbeit, Mathe", e.Summary);
            Assert.Equal("Erste Zeile\nzweite Zeile mit Leerzeichen; und \\ Rest", e.Description);
        }
    }

    [Fact]
    public void A_backslash_before_an_n_is_not_a_line_break() => Assert.Equal("C:\\neu", One("UID:b", "DTSTART:20261119T070000Z", "SUMMARY:C:\\\\neu").Summary);

    [Fact]
    public async Task A_character_split_by_a_fold_is_whole_again_with_and_without_BOM()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(Cal(Event("UID:s", "DTSTART:20261119T070000Z", "SUMMARY:Grüße")));
        var at = Array.IndexOf(bytes, (byte)0xC3) + 1;                        // between the two bytes of the first umlaut
        byte[] folded = [.. bytes[..at], (byte)'\r', (byte)'\n', (byte)' ', .. bytes[at..]];
        foreach (var file in new[] { folded, [0xEF, 0xBB, 0xBF, .. folded] })
        {
            var read = await IcsReader.ReadAsync(new MemoryStream(file), Berlin);
            Assert.True(read.IsCalendar);
            Assert.Equal("Grüße", Assert.Single(read.Events).Summary);
        }
        Assert.Equal("x", Assert.Single(IcsReader.Read("\uFEFF" + Cal(Event("UID:b", "DTSTART:20261119T070000Z", "SUMMARY:x")), Berlin).Events).Summary);
    }

    [Fact]
    public void Times_in_UTC_in_a_named_zone_floating_and_unknown()
    {
        var read = Read(
            Event("UID:1", "SUMMARY:Utc", "DTSTART:20261210T100000Z", "DTEND:20261210T110000Z"),
            Event("UID:2", "SUMMARY:Berlin", "DTSTART;TZID=Europe/Berlin:20261210T100000", "DURATION:PT90M"),
            Event("UID:3", "SUMMARY:Floating", "DTSTART:20261210T100000", "DTEND:20261210T110000"),
            Event("UID:4", "SUMMARY:Unknown", "DTSTART;TZID=Not/AZone:20261210T100000", "DTEND;TZID=Not/AZone:20261210T110000"));
        var e = read.Events.ToDictionary(x => x.Summary);
        Assert.Equal(IcsTimeKind.Utc, e["Utc"].Start.Kind);
        Assert.Equal(Utc(2026, 12, 10, 10), e["Utc"].Start.ToInstant());
        Assert.Equal(Utc(2026, 12, 10, 9), e["Berlin"].Start.ToInstant());
        Assert.Equal(TimeSpan.FromMinutes(90), e["Berlin"].End.ToInstant() - e["Berlin"].Start.ToInstant());
        Assert.Equal(IcsTimeKind.Floating, e["Floating"].Start.Kind);
        Assert.Equal(Utc(2026, 12, 10, 9), e["Floating"].Start.ToInstant());
        Assert.False(e["Floating"].Start.ZoneUnknown);
        Assert.True(e["Unknown"].Start.ZoneUnknown);
        Assert.Equal(Berlin, e["Unknown"].Start.Zone);
        Assert.Equal(["Not/AZone"], read.UnknownZones);
    }

    [Fact]
    public void A_floating_time_follows_summer_time_in_the_callers_zone()
    {
        Assert.Equal(Utc(2026, 11, 19, 7), One("UID:w", "DTSTART:20261119T080000").Start.ToInstant());
        Assert.Equal(Utc(2026, 7, 1, 6), One("UID:s", "DTSTART:20260701T080000").Start.ToInstant());
    }

    [Theory]
    [InlineData("W. Europe Standard Time", "Europe/Berlin")]
    [InlineData("\"Eastern Standard Time\"", "America/New_York")]
    [InlineData("GMT Standard Time", "Europe/London")]
    [InlineData("/mozilla.org/20050126_1/Europe/Berlin", "Europe/Berlin")]
    [InlineData("America/Argentina/Buenos_Aires", "America/Argentina/Buenos_Aires")]
    public void Windows_names_and_prefixed_names_are_known(string tzid, string iana)
    {
        var e = One("UID:z", "DTSTART;TZID=" + tzid + ":20261119T080000");
        Assert.False(e.Start.ZoneUnknown);
        Assert.Equal(TimeZoneInfo.FindSystemTimeZoneById(iana).GetUtcOffset(e.Start.Local), e.Start.Zone.GetUtcOffset(e.Start.Local));
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("/etc/passwd")]
    [InlineData("zone.tab")]
    [InlineData("Europe")]
    public void A_zone_name_is_never_a_path(string tzid) => Assert.True(One("UID:p", "DTSTART;TZID=" + tzid + ":20261119T080000").Start.ZoneUnknown);

    [Fact]
    public void The_VTIMEZONE_of_the_file_gives_a_zone_of_its_own()
    {
        var zone = "BEGIN:VTIMEZONE\r\nTZID:Made Up Zone\r\nBEGIN:STANDARD\r\nDTSTART:16011028T030000\r\nRRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=10\r\nTZOFFSETFROM:+0200\r\nTZOFFSETTO:+0100\r\nEND:STANDARD\r\n"
            + "BEGIN:DAYLIGHT\r\nDTSTART:16010325T020000\r\nRRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=3\r\nTZOFFSETFROM:+0100\r\nTZOFFSETTO:+0200\r\nEND:DAYLIGHT\r\nEND:VTIMEZONE\r\n";
        // the zone stands after the event: it is still used
        var read = IcsReader.Read(Cal(Event("UID:w", "DTSTART;TZID=Made Up Zone:20261119T080000"), Event("UID:s", "DTSTART;TZID=Made Up Zone:20260701T080000"), zone), TimeZoneInfo.Utc);
        Assert.Empty(read.UnknownZones);
        Assert.Equal([Utc(2026, 11, 19, 7), Utc(2026, 7, 1, 6)], read.Events.Select(e => e.Start.ToInstant()));
    }

    [Fact]
    public void An_all_day_event_over_several_days_and_one_without_an_end()
    {
        var e = One("UID:h", "DTSTART;VALUE=DATE:20261224", "DTEND;VALUE=DATE:20261227");
        Assert.Equal(3, (e.End.Local - e.Start.Local).Days);
        var single = One("UID:h", "DTSTART;VALUE=DATE:20261224");
        Assert.Equal(1, (single.End.Local - single.Start.Local).Days);
        var backwards = One("UID:h", "DTSTART;VALUE=DATE:20261224", "DTEND;VALUE=DATE:20261224");
        Assert.Equal(1, (backwards.End.Local - backwards.Start.Local).Days);
    }

    [Fact]
    public void An_end_before_the_start_is_pulled_up_to_the_start()
    {
        var e = One("UID:e", "DTSTART:20261119T080000Z", "DTEND:20261119T070000Z");
        Assert.Equal(e.Start, e.End);
        Assert.Equal(e.Start, One("UID:n", "DTSTART:20261119T080000Z").End);
    }

    [Theory]
    [InlineData("P1D", 24, 0)]
    [InlineData("P2W", 336, 0)]
    [InlineData("PT1H30M", 1, 30)]
    [InlineData("P1DT2H", 26, 0)]
    public void DURATION_gives_the_end(string duration, int hours, int minutes)
    {
        var e = One("UID:d", "DTSTART:20261119T080000Z", "DURATION:" + duration);
        Assert.Equal(new TimeSpan(hours, minutes, 0), e.End.ToInstant() - e.Start.ToInstant());
    }

    [Fact]
    public void A_day_of_a_DURATION_keeps_the_wall_clock_over_the_change_to_summer_time()
    {
        var e = One("UID:d", "DTSTART;TZID=Europe/Berlin:20260328T120000", "DURATION:P1D");
        Assert.Equal(new DateTime(2026, 3, 29, 12, 0, 0), e.End.Local);
        Assert.Equal(TimeSpan.FromHours(23), e.End.ToInstant() - e.Start.ToInstant());
    }

    [Fact]
    public void A_time_in_the_gap_moves_forward_and_a_time_that_comes_twice_is_the_first()
    {
        Assert.Equal(Utc(2026, 3, 29, 1, 30), One("UID:g", "DTSTART;TZID=Europe/Berlin:20260329T023000").Start.ToInstant());
        Assert.Equal(Utc(2026, 10, 25, 0, 30), One("UID:a", "DTSTART;TZID=Europe/Berlin:20261025T023000").Start.ToInstant());
    }

    [Fact]
    public void A_series_over_summer_time_with_a_changed_and_a_removed_date()
    {
        var read = Read(
            Event("UID:r@example.com", "SUMMARY:Series", "DTSTART;TZID=Europe/Berlin:20260322T080000", "DTEND;TZID=Europe/Berlin:20260322T090000", "RRULE:FREQ=WEEKLY;BYDAY=SU;COUNT=4",
                "EXDATE;TZID=Europe/Berlin:20260405T080000,20260412T080000", "EXDATE:20260419T060000Z", "RDATE;TZID=Europe/Berlin:20260501T080000"),
            Event("UID:r@example.com", "SUMMARY:Moved", "SEQUENCE:2", "RECURRENCE-ID;TZID=Europe/Berlin:20260329T080000", "DTSTART;TZID=Europe/Berlin:20260329T100000", "DTEND;TZID=Europe/Berlin:20260329T110000"),
            Event("UID:r@example.com", "STATUS:CANCELLED", "RECURRENCE-ID:20260322T070000Z"));
        Assert.Equal(3, read.Events.Count);
        var series = read.Events[0];
        Assert.Equal("FREQ=WEEKLY;BYDAY=SU;COUNT=4", series.Rule!.Text);
        Assert.Equal(IcsFrequency.Weekly, series.Rule.Frequency);
        Assert.Equal(4, series.Rule.Count);
        Assert.Equal([new IcsWeekday(0, DayOfWeek.Sunday)], series.Rule.ByDay);
        Assert.Equal([Utc(2026, 4, 5, 6), Utc(2026, 4, 12, 6), Utc(2026, 4, 19, 6)], series.ExDates.Select(x => x.ToInstant()));
        Assert.Equal(Utc(2026, 5, 1, 6), Assert.Single(series.RDates).ToInstant());
        Assert.Equal(2, read.Events[1].Sequence);
        Assert.Equal(Utc(2026, 3, 29, 6), read.Events[1].RecurrenceId!.ToInstant());
        var gone = read.Events[2];
        Assert.Equal(IcsStatus.Cancelled, gone.Status);
        Assert.Equal(gone.RecurrenceId, gone.Start);                                  // a removed date without DTSTART starts where it was
        Assert.Equal(Utc(2026, 3, 22, 7), gone.Start.ToInstant());
    }

    [Fact]
    public void The_other_fields()
    {
        var e = One("UID:x", "SUMMARY:x", "LOCATION:R 204", "URL:https://example.com/a?b=1,2", "STATUS:TENTATIVE", "TRANSP:TRANSPARENT", "CLASS:CONFIDENTIAL", "CATEGORIES:School,A\\, B", "CATEGORIES:Third",
            "LAST-MODIFIED:20261101T120000Z", "DTSTART:20261119T080000Z", "DTEND:20261119T090000Z", "ATTENDEE;CN=\"Made: Up\":mailto:someone@example.com",
            "BEGIN:VALARM", "ACTION:DISPLAY", "TRIGGER:-PT15M", "END:VALARM", "BEGIN:VALARM", "ACTION:AUDIO", "TRIGGER;RELATED=END:-PT2H", "END:VALARM",
            "BEGIN:VALARM", "ACTION:DISPLAY", "TRIGGER;VALUE=DATE-TIME:20261118T080000Z", "END:VALARM", "BEGIN:VALARM", "ACTION:NONE", "TRIGGER;VALUE=DATE-TIME:19760401T005545Z", "END:VALARM");
        Assert.Equal("R 204", e.Location);
        Assert.Equal("https://example.com/a?b=1,2", e.Url);
        Assert.Equal(IcsStatus.Tentative, e.Status);
        Assert.True(e.Free);
        Assert.Equal(IcsClass.Confidential, e.Class);
        Assert.Equal(["School", "A, B", "Third"], e.Categories);
        Assert.Equal(Utc(2026, 11, 1, 12), e.LastModified);
        Assert.Equal([15, 60, 1440], e.AlarmMinutes);
        Assert.Equal(IcsClass.Private, One("UID:y", "DTSTART:20261119T080000Z", "CLASS:X-SECRET").Class);
    }

    [Fact]
    public void A_colon_inside_a_quoted_parameter_does_not_end_the_name()
        => Assert.Equal(Utc(2026, 11, 19, 7), One("UID:q", "DTSTART;X-NOTE=\"a:b;c\":20261119T070000Z").Start.ToInstant());

    [Fact]
    public void Events_that_cannot_be_read_are_skipped_counted_and_named_with_their_line()
    {
        var read = Read(
            Event("UID:n", "SUMMARY:no start"),
            Event("UID:d", "DTSTART:nonsense"),
            Event("UID:o", "DTSTART:00010101T000000", "DTEND:99991231T235959"),
            Event("UID:r", "DTSTART:20261119T070000Z", "RRULE:FREQ=SOMETIMES"),
            Event("UID:" + new string('u', 600), "DTSTART:20261119T070000Z"),
            Event("UID:ok", "DTSTART:20261119T070000Z", "SUMMARY:good"));
        Assert.Equal("good", Assert.Single(read.Events).Summary);
        Assert.Equal(5, read.Skipped);
        Assert.Equal(["no_start", "bad_time", "bad_time", "bad_rule", "bad_uid"], read.Problems.Select(p => p.Code));
        Assert.Equal(3, read.Problems[0].Line);
    }

    [Theory]
    [InlineData("FREQ=WEEKLY;BYWEEKNO=20")]
    [InlineData("FREQ=YEARLY;BYYEARDAY=100")]
    [InlineData("FREQ=DAILY;BYHOUR=9;BYMINUTE=30")]
    [InlineData("FREQ=MONTHLY;BYDAY=MO;BYSETPOS=-1")]
    [InlineData("FREQ=HOURLY")]
    [InlineData("FREQ=MONTHLY;BYDAY=-1FR;UNTIL=20271231T230000Z;INTERVAL=2;WKST=SU")]
    public void A_valid_rule_is_kept_for_the_app_to_judge(string rule) => Assert.Equal(rule, One("UID:r", "DTSTART:20261119T070000Z", "RRULE:" + rule).Rule!.Text);

    [Theory]
    [InlineData("FREQ=DAILY;BYMONTH=13")]
    [InlineData("INTERVAL=2")]
    [InlineData("FREQ=DAILY;INTERVAL=0")]
    [InlineData("FREQ=DAILY;FREQ=DAILY")]
    [InlineData("FREQ=DAILY;X-OTHER=1")]
    [InlineData("FREQ=MONTHLY;BYDAY=99MO")]
    public void An_invalid_rule_is_none(string rule) => Assert.Null(IcsRule.Parse(rule));

    [Fact]
    public void Name_method_no_uid_and_what_is_not_an_event()
    {
        var read = IcsReader.Read("BEGIN:VCALENDAR\r\nMETHOD:publish\r\nX-WR-CALNAME:Family\\, made up\r\nBEGIN:VTODO\r\nSUMMARY:t\r\nEND:VTODO\r\n" + Event("DTSTART:20261119T070000Z") + "END:VCALENDAR\r\n", Berlin);
        Assert.Equal("Family, made up", read.Name);
        Assert.Equal("PUBLISH", read.Method);
        Assert.Equal("", Assert.Single(read.Events).Uid);
    }

    [Theory]
    [InlineData("this is not a calendar")]
    [InlineData("")]
    [InlineData("END:VEVENT\r\nEND:VALARM\r\n:\r\n;\r\nBEGIN\r\n")]
    public void Garbage_gives_no_events_and_no_crash(string text)
    {
        var read = IcsReader.Read(text, Berlin);
        Assert.Empty(read.Events);
        Assert.False(read.IsCalendar);
    }

    [Fact]
    public void A_file_in_the_style_of_Google()
    {
        var read = IcsReader.Read("""
            BEGIN:VCALENDAR
            PRODID:-//Google Inc//Google Calendar 70.9054//EN
            VERSION:2.0
            CALSCALE:GREGORIAN
            METHOD:PUBLISH
            X-WR-CALNAME:Example family
            X-WR-TIMEZONE:Europe/Berlin
            BEGIN:VTIMEZONE
            TZID:Europe/Berlin
            X-LIC-LOCATION:Europe/Berlin
            BEGIN:DAYLIGHT
            TZOFFSETFROM:+0100
            TZOFFSETTO:+0200
            TZNAME:CEST
            DTSTART:19700329T020000
            RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU
            END:DAYLIGHT
            END:VTIMEZONE
            BEGIN:VEVENT
            DTSTART;TZID=Europe/Berlin:20261201T170000
            DTEND;TZID=Europe/Berlin:20261201T180000
            RRULE:FREQ=WEEKLY;WKST=MO;BYDAY=TU
            DTSTAMP:20261101T100000Z
            UID:abc123def456@google.example.com
            CREATED:20261001T100000Z
            DESCRIPTION:Bring shoes
            LAST-MODIFIED:20261002T100000Z
            LOCATION:Example hall
            SEQUENCE:0
            STATUS:CONFIRMED
            SUMMARY:Training
            TRANSP:OPAQUE
            BEGIN:VALARM
            ACTION:DISPLAY
            DESCRIPTION:This is an event reminder
            TRIGGER:-P0DT0H10M0S
            END:VALARM
            END:VEVENT
            END:VCALENDAR
            """, TimeZoneInfo.Utc);
        var e = Assert.Single(read.Events);
        Assert.Equal(("Example family", "Training", "Bring shoes", "Example hall", false), (read.Name, e.Summary, e.Description, e.Location, e.Free));
        Assert.Equal(Utc(2026, 12, 1, 16), e.Start.ToInstant());
        Assert.Equal([10], e.AlarmMinutes);
        Assert.Equal(DayOfWeek.Monday, e.Rule!.WeekStart);
    }

    [Fact]
    public void A_file_in_the_style_of_Apple()
    {
        var read = IcsReader.Read("""
            BEGIN:VCALENDAR
            VERSION:2.0
            PRODID:-//Apple Inc.//macOS 15.0//EN
            CALSCALE:GREGORIAN
            BEGIN:VEVENT
            TRANSP:TRANSPARENT
            UID:0F1E2D3C-0000-4000-8000-000000000001
            DTSTART;VALUE=DATE:20261224
            DTEND;VALUE=DATE:20261227
            SUMMARY:Holidays
            X-APPLE-STRUCTURED-LOCATION;VALUE=URI;X-TITLE="Home:1":geo:0,0
            BEGIN:VALARM
            X-WR-ALARMUID:1
            UID:1
            TRIGGER:-PT15H
            ACTION:DISPLAY
            DESCRIPTION:Reminder
            END:VALARM
            END:VEVENT
            END:VCALENDAR
            """, Berlin);
        var e = Assert.Single(read.Events);
        Assert.Equal(("0F1E2D3C-0000-4000-8000-000000000001", true, true), (e.Uid, e.AllDay, e.Free));
        Assert.Equal([900], e.AlarmMinutes);
        Assert.Equal(new DateTime(2026, 12, 27), e.End.Local);
    }

    [Fact]
    public void A_file_in_the_style_of_Outlook()
    {
        var read = IcsReader.Read("""
            BEGIN:VCALENDAR
            PRODID:-//Microsoft Corporation//Outlook 16.0 MIMEDIR//EN
            VERSION:2.0
            METHOD:PUBLISH
            BEGIN:VTIMEZONE
            TZID:W. Europe Standard Time
            BEGIN:STANDARD
            DTSTART:16011028T030000
            RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=10
            TZOFFSETFROM:+0200
            TZOFFSETTO:+0100
            END:STANDARD
            BEGIN:DAYLIGHT
            DTSTART:16010325T020000
            RRULE:FREQ=YEARLY;BYDAY=-1SU;BYMONTH=3
            TZOFFSETFROM:+0100
            TZOFFSETTO:+0200
            END:DAYLIGHT
            END:VTIMEZONE
            BEGIN:VEVENT
            CLASS:PUBLIC
            CREATED:20261001T100000Z
            DESCRIPTION:Agenda:\n\n- one\n
            DTEND;TZID="W. Europe Standard Time":20260715T110000
            DTSTART;TZID="W. Europe Standard Time":20260715T100000
            PRIORITY:5
            SUMMARY;LANGUAGE=de:Meeting
            UID:040000008200E00074C5B7101A82E00800000000000000000000000000000000
            X-ALT-DESC;FMTTYPE=text/html:<html></html>
            X-MICROSOFT-CDO-BUSYSTATUS:BUSY
            END:VEVENT
            END:VCALENDAR
            """, TimeZoneInfo.Utc);
        var e = Assert.Single(read.Events);
        Assert.Equal(("Meeting", "Agenda:\n\n- one", IcsClass.Public), (e.Summary, e.Description, e.Class));
        Assert.Equal(Utc(2026, 7, 15, 8), e.Start.ToInstant());
        Assert.False(e.Start.ZoneUnknown);
    }
}
