using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The day bar (decision 965): the markup of a row, spans over midnight, the limits, the legend, the words for a screen reader.</summary>
public class DayBarTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly);

    private static string Render(IComponent c, string language = "en", PageUses? uses = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real[language], "tok", null, uses);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static DayBar Bar(int? now, params DayBarRow[] rows) => new("daybar.today", rows) { Now = now };

    private static DayBarRow Row(string? label, bool today, params DaySpan[] spans) => new(spans, label, today);

    private static int Count(string text, string part) => text.Split(part).Length - 1;

    [Fact]
    public void A_row_is_a_track_with_spans_in_quarter_hour_classes_a_line_of_now_and_its_words()
    {
        var uses = new PageUses();
        var html = Render(Bar(14 * 60 + 30, Row("Mon", true, new DaySpan(1080, 1380, DayTone.Accent, "Evening"))), uses: uses);
        Assert.Contains("role=\"group\"", html);
        Assert.Contains("<i class=\"dbar-accent dbar-l-72 dbar-w-20\"></i>", html);
        Assert.Contains("<b class=\"dbar-l-58\"></b>", html);
        Assert.Contains("<span class=\"sr-only\">Mon: Evening 18:00 to 23:00, now 14:30</span>", html);
        Assert.Contains("<span>0</span><span>6</span><span>12</span><span>18</span><span>24</span>", html);
        Assert.DoesNotContain("style", html);
        Assert.Contains("c/DayBar.css", uses.Files);
    }

    [Fact]
    public void The_line_of_now_is_only_in_todays_row()
    {
        var html = Render(Bar(600, Row("Mon", false), Row("Tue", true)));
        Assert.Equal(1, Count(html, "<b "));
        Assert.Contains("Mon: nothing</span>", html);
        Assert.Contains("Tue: nothing, now 10:00</span>", html);
    }

    [Fact]
    public void A_span_over_midnight_goes_on_at_the_start_of_the_next_row()
    {
        var html = Render(Bar(null, Row("Mon", false, new DaySpan(1320, 120, DayTone.Info, "Night")), Row("Tue", false)));
        var rows = html.Split("class=\"dbar-row\"");
        Assert.Contains("dbar-info dbar-l-88 dbar-w-8", rows[1]);
        Assert.Contains("Mon: Night 22:00 to 02:00</span>", rows[1]);
        Assert.Contains("dbar-info dbar-l-0 dbar-w-8", rows[2]);
        Assert.Contains("Tue: Night 00:00 to 02:00</span>", rows[2]);
    }

    [Fact]
    public void In_a_single_row_the_rest_stands_at_the_start_of_the_same_bar_and_is_said_once()
    {
        var html = Render(Bar(null, Row(null, false, new DaySpan(1320, 120, DayTone.Info, "Night"))));
        Assert.Contains("dbar-l-0 dbar-w-8", html);
        Assert.Contains("dbar-l-88 dbar-w-8", html);
        Assert.Contains("<span class=\"sr-only\">Night 22:00 to 02:00</span>", html);
        Assert.Contains("class=\"dbar bare\"", html);
    }

    [Fact]
    public void The_rest_of_the_last_of_several_rows_has_no_row()
    {
        var html = Render(Bar(null, Row("Mon", false), Row("Tue", false, new DaySpan(1320, 120, DayTone.Info, "Night"))));
        Assert.Equal(1, Count(html, "<i class=\"dbar-info dbar-l-"));
    }

    [Fact]
    public void The_ends_of_the_day_and_a_very_short_span_stay_inside_the_bar()
    {
        var html = Render(Bar(1440, Row(null, true, new DaySpan(0, 1440, DayTone.Accent, "All day"), new DaySpan(1439, 1440, DayTone.Warn, "Late"))));
        Assert.Contains("dbar-accent dbar-l-0 dbar-w-96", html);
        Assert.Contains("dbar-warn dbar-l-95 dbar-w-1", html);
        Assert.Contains("<b class=\"dbar-l-96\"></b>", html);
        Assert.Contains("All day 00:00 to 24:00", html);
    }

    [Fact]
    public void Minutes_outside_the_day_and_more_than_seven_rows_are_refused()
    {
        foreach (var (from, to) in new[] { (-1, 60), (0, 1441), (1441, 0), (60, -5) })
            Assert.Throws<ArgumentOutOfRangeException>(() => Bar(null, Row(null, false, new DaySpan(from, to, DayTone.Accent, "x"))));
        Assert.Throws<ArgumentException>(() => Bar(null, Row(null, false, new DaySpan(60, 60, DayTone.Accent, "x"))));
        Assert.Throws<ArgumentOutOfRangeException>(() => Bar(-1, Row(null, true)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Bar(1441, Row(null, true)));
        Assert.Throws<ArgumentException>(() => Bar(null));
        Assert.Throws<ArgumentException>(() => Bar(null, [.. Enumerable.Range(0, 8).Select(_ => Row(null, false))]));
        Render(Bar(null, [.. Enumerable.Range(0, 7).Select(_ => Row(null, false))]));
    }

    [Fact]
    public void The_legend_names_each_tone_once()
    {
        var html = Render(Bar(null,
            Row("Mon", false, new DaySpan(1080, 1380, DayTone.Accent, "Evening", "Window"), new DaySpan(180, 225, DayTone.Info, "Care")),
            Row("Sat", false, new DaySpan(540, 1380, DayTone.Accent, "Weekend", "Window"), new DaySpan(180, 225, DayTone.Info, "Care"))));
        var legend = html[html.IndexOf("class=\"dbar-legend\"", StringComparison.Ordinal)..];
        Assert.Equal(1, Count(legend, ">Window<"));
        Assert.Equal(1, Count(legend, ">Care<"));
        Assert.Equal(2, Count(legend, "<i "));
        Assert.DoesNotContain("Evening", legend);
    }

    [Fact]
    public void Words_of_the_app_are_encoded_and_the_base_words_follow_the_language()
    {
        var html = Render(Bar(870, Row("<b>", true, new DaySpan(0, 60, DayTone.Neutral, "A & <script>", "\"K\""))), "de");
        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("><b><", html);
        Assert.Contains("&lt;b&gt;: A &amp; &lt;script&gt; 00:00 bis 01:00, jetzt 14:30", html);
        Assert.Contains("&quot;K&quot;", html);
    }
}
