using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary><see cref="ClockPick"/> and <see cref="CalendarPick"/>: their server markup, and the geometry of the face (node).</summary>
public class ClockPickTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly);

    private static (string Html, IReadOnlyList<string> Files) Render(IComponent c)
    {
        var uses = new PageUses();
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, uses);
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

    [Fact]
    public Task The_face_reads_a_point_and_typed_digits() =>
        NodeRun.Test("clockpick.test.js", TestContext.Current.CancellationToken, "ClockPick/ClockPlan.js");
}
