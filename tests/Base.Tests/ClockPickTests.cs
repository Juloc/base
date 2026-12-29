using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary><see cref="ClockPick"/> and <see cref="CalendarPick"/>: their server markup, and the geometry of the face (node).</summary>
public class ClockPickTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly);

    private static (string Html, IReadOnlyList<string> Files) Render(IComponent c, string language = "en", string now = "2026-12-28T10:00:00Z", string zone = "UTC")
    {
        var uses = new PageUses();
        var buffer = new ArrayBufferWriter<byte>();
        var at = new FormatContext(TimeZoneInfo.FindSystemTimeZoneById(zone), DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture));
        var h = new Html(buffer, Real[language], "test-token", null, uses, at);
        c.Write(ref h);
        return (Encoding.UTF8.GetString(buffer.WrittenSpan), uses.Files);
    }

    [Fact]
    public void The_clock_keeps_a_real_time_field_under_its_name()
    {
        var (field, files) = Render(new ClockPick("at", new TimeOnly(14, 5)) { Id = "f-at" });
        Assert.Contains("<input class=\"input\" id=\"f-at\" name=\"at\" type=\"time\" value=\"14:05\">", field);
        Assert.Contains("ck-button", field);
        Assert.Contains(">14:05</span>", field);
        Assert.Contains("c/ClockPick.js", files);
        var open = Render(new ClockPick("value") { Open = true }).Html;
        Assert.Contains("data-open", open);
        Assert.DoesNotContain("ck-button", open);
        Assert.DoesNotMatch(@"\sstyle=|\son[a-z]+=", field + open);
    }

    [Fact]
    public void The_open_calendar_is_the_date_picker_over_a_real_date_field_and_sends_at_once()
    {
        var (html, files) = Render(new CalendarPick("value", new DateOnly(2026, 12, 29), "whenpick.day_label"));
        Assert.Contains("name=\"value\" type=\"date\"", html);
        Assert.Contains("value=\"2026-12-29\"", html);
        Assert.Contains("data-open", html);
        Assert.Contains("data-at-once", html);
        Assert.Contains("type=\"submit\"", html);                                 // without script there is a key
        Assert.Contains("c/DatePicker.js", files);
    }

    private static string Month(DateOnly? value, string language = "en", string now = "2026-12-28T10:00:00Z", string zone = "UTC", DayOfWeek first = DayOfWeek.Monday) =>
        Render(new CalendarPick("on", value, "whenpick.day_label") { FirstDay = first }, language, now, zone).Html;

    private static string[] All(string html, string pattern) => [.. System.Text.RegularExpressions.Regex.Matches(html, pattern).Select(m => m.Groups[1].Value)];

    [Fact]
    public void The_open_calendar_is_written_with_the_month_of_the_chosen_day_today_and_the_choice()
    {
        var html = Month(new DateOnly(2026, 12, 29));
        Assert.Contains("<div class=\"bd-pop bd-inline\">", html);
        Assert.Contains("<span>December 2026</span>", html);
        Assert.Equal(["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"], All(html, "<th scope=\"col\">([^<]*)</th>"));
        var days = All(html, "data-iso=\"([^\"]*)\"");
        Assert.Equal((42, "2026-11-30", "2027-01-10"), (days.Length, days[0], days[^1]));
        Assert.Equal(["2026-12-28"], All(html, "<td class=\"mg-cell today\"><button class=\"mg-day\" type=\"button\" data-iso=\"([^\"]*)\""));
        Assert.Equal(["2026-12-29"], All(html, "<td class=\"mg-cell sel\"><button class=\"mg-day\" type=\"button\" data-iso=\"([^\"]*)\" tabindex=\"0\""));
        Assert.Contains("data-today=\"2026-12-28\"", html);
        Assert.DoesNotContain("data-week", html);
    }

    [Fact]
    public void The_month_speaks_the_persons_language()
    {
        var html = Month(new DateOnly(2026, 3, 5), "de");
        Assert.Contains("<span>M\u00e4rz 2026</span>", html.Replace("&#228;", "\u00e4").Replace("&#xE4;", "\u00e4"));
        Assert.Equal(["Mo", "Di", "Mi", "Do", "Fr", "Sa", "So"], All(html, "<th scope=\"col\">([^<]*)</th>"));
        Assert.Contains("aria-label=\"05.03.2026\"", html);
    }

    [Fact]
    public void Today_is_the_day_of_the_persons_zone_at_the_turn_of_a_day()
    {
        const string late = "2026-12-31T23:30:00Z";
        var berlin = Month(null, now: late, zone: "Europe/Berlin");
        Assert.Contains("data-today=\"2027-01-01\"", berlin);
        Assert.Contains("<span>January 2027</span>", berlin);
        var york = Month(null, now: late, zone: "America/New_York");
        Assert.Contains("data-today=\"2026-12-31\"", york);
        Assert.Contains("<span>December 2026</span>", york);
    }

    [Fact]
    public void Another_first_weekday_moves_the_columns_and_tells_the_script()
    {
        var html = Month(new DateOnly(2026, 12, 29), first: DayOfWeek.Sunday);
        Assert.Contains("data-week=\"0\"", html);
        Assert.Equal("Sun", All(html, "<th scope=\"col\">([^<]*)</th>")[0]);
        Assert.Equal("2026-11-29", All(html, "data-iso=\"([^\"]*)\"")[0]);
    }

    [Fact]
    public void The_open_clock_is_written_with_its_face_at_the_time()
    {
        var html = Render(new ClockPick("at", new TimeOnly(14, 5)) { Open = true }).Html;
        Assert.Equal(["14", "05"], All(html, "<input class=\"ck-plate[^>]*value=\"([^\"]*)\""));
        Assert.Equal(24, All(html, "data-n=\"([0-9]+)\"").Length);
        Assert.Contains("<circle class=\"ck-knob\" r=\"19\" cx=\"186.89\" cy=\"94\">", html);      // 14 o'clock on the inner ring, as ClockPlan.hourPlace
        Assert.Contains("<g data-of=\"hour\">", html);
    }

    [Fact]
    public void Without_a_time_the_face_starts_at_the_next_full_hour_of_the_persons_zone_and_the_field_stays_empty()
    {
        var html = Render(new ClockPick("at") { Open = true }, now: "2026-12-28T22:30:00Z", zone: "Europe/Berlin").Html;
        Assert.Equal(["00", "00"], All(html, "<input class=\"ck-plate[^>]*value=\"([^\"]*)\""));
        Assert.Contains("type=\"time\" value=\"\">", html);
    }

    [Fact]
    public Task The_face_reads_a_point_and_typed_digits() =>
        NodeRun.Test("clockpick.test.js", TestContext.Current.CancellationToken, "ClockPick/ClockPlan.js");
}
