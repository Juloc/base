using System.Buffers;
using System.Text;
using Base.Ui;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Base.Tests;

/// <summary><see cref="WhenPick"/>: its markup, what it reads from a post, and what its script decides (node).</summary>
public class WhenPickTests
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

    private static FormData Form(params (string Name, string Value)[] fields) =>
        new(new FormCollection(fields.ToDictionary(f => f.Name, f => new StringValues(f.Value))));

    [Fact]
    public void Two_native_inputs_under_their_names_and_everything_written_as_the_script_leaves_it()
    {
        var (html, files) = Render(new WhenPick(new DateOnly(2026, 12, 24), new TimeOnly(18, 5)) { DayName = "remind_day", TimeName = "remind_time" });
        Assert.Contains("name=\"remind_day\" type=\"date\" value=\"2026-12-24\"", html);
        Assert.Contains("name=\"remind_time\" type=\"time\" value=\"18:05\"", html);
        Assert.DoesNotContain("data-quick", html);
        Assert.Contains("<b-clockpick class=\"ck\"", html);
        Assert.Contains("c/ClockPick.js", files);
        Assert.Contains("bd-text", html);                                         // the date field only wires what the server wrote
        Assert.Contains("24 Dec 2026", html);
        Assert.DoesNotContain("aria-label=\"Clear the day\" hidden", html);
        var empty = Render(new WhenPick()).Html;
        Assert.Contains("value=\"\" placeholder=\"Date\"", empty);
        Assert.Contains("aria-label=\"Clear the day\" hidden", empty);
        Assert.Contains("data-empty=\"Date\"", html);
        Assert.Contains("c/WhenPick.js", files);
        Assert.True(files.ToList().IndexOf("c/DatePicker.js") < files.ToList().IndexOf("c/WhenPick.js"));
        Assert.DoesNotMatch(@"\sstyle=|\son[a-z]+=", html);
    }

    [Fact]
    public void Nothing_sent_or_empty_is_nothing()
    {
        foreach (var form in new[] { Form(), Form(("day", ""), ("time", " ")) })
        {
            Assert.True(WhenPick.TryRead(form, out var day, out var time, out var wrong));
            Assert.Null(day); Assert.Null(time); Assert.Null(wrong);
        }
    }

    [Fact]
    public void A_day_a_time_and_only_a_time_are_read()
    {
        Assert.True(WhenPick.TryRead(Form(("day", "2026-12-24"), ("time", "07:30")), out var day, out var time, out _));
        Assert.Equal(new DateOnly(2026, 12, 24), day); Assert.Equal(new TimeOnly(7, 30), time);
        Assert.True(WhenPick.TryRead(Form(("at", "07:30:00")), out day, out time, out _, "on", "at"));
        Assert.Null(day); Assert.Equal(new TimeOnly(7, 30), time);
    }

    [Theory]
    [InlineData("24.12.2026", "", "day")]
    [InlineData("2026-02-30", "", "day")]
    [InlineData("2026-12-24", "25:00", "time")]
    [InlineData("", "<b>", "time")]
    public void What_is_no_day_or_time_names_its_field(string d, string t, string field)
    {
        Assert.False(WhenPick.TryRead(Form(("day", d), ("time", t)), out var day, out var time, out var wrong));
        Assert.Equal(field, wrong); Assert.Null(day); Assert.Null(time);
    }

    [Fact]
    public Task The_script_decides_suggestions_and_choices() =>
        NodeRun.Test("whenpick.test.js", TestContext.Current.CancellationToken, "WhenPick/WhenPickPlan.js");
}
