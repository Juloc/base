using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The four states of the parts (UI plan step 5b, decision 810): an empty place is the one EmptyState, what cannot be used now says so in the markup, and a failure of one thing is the mark with its words.</summary>
public class States5bTests
{
    private static readonly (string, string)[] Words =
    [
        ("t.empty", "Nothing here"), ("t.a", "Alpha"), ("t.days", "Days"), ("day.empty", "No day"), ("feed.empty", "No feed"), ("chart.empty", "No chart"), ("spark.empty", "No spark"),
        ("t.label", "Label"), ("t.open", "Open"), ("t.export", "Export"), ("jobpanel.retry", "Try again"), ("err.failed", "It failed"), ("t.name", "Name"),
    ];

    private static string R(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(Words), "token");
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private sealed record Row(string Name);
    private sealed record Day(DateOnly At);

    [Fact]
    public void A_disabled_chip_and_menu_item_say_so_and_have_no_address()
    {
        var chips = R(new Chips("t.label", new Chip("/x", "t.a"), new Chip("/y", "t.a", Disabled: true)));
        Assert.Contains("<a class=\"chip\" href=\"/x\">Alpha</a>", chips);
        Assert.Contains("<a class=\"chip\" aria-disabled=\"true\">Alpha</a>", chips);
        Assert.DoesNotContain("/y", chips);

        var menu = R(new Menu("t.label", MenuItem.Link("t.open", "/open"), MenuItem.Link("t.export", "/export").Off(), MenuItem.Post("t.export", "/post").Off()));
        Assert.Contains("href=\"/open\"", menu);
        Assert.Contains("<a class=\"menu-item\" aria-disabled=\"true\">", menu);
        Assert.DoesNotContain("/export", menu);
        Assert.Matches("<button class=\"menu-item\" type=\"submit\" disabled>", menu);
    }


    [Fact]
    public void A_notification_panel_waits_as_a_skeleton_not_as_a_pulsing_line()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(("notif.loading", "Loading"), ("notif.none", "None"), ("notif.none_text", "Nothing"), ("notif.open", "Open")), "token");
        DeskPanel.Write(ref h, 0);
        var html = Encoding.UTF8.GetString(buffer.WrittenSpan);
        Assert.Contains("<div class=\"notice-loading\" role=\"status\" hidden><span class=\"sr-only\">Loading</span><span class=\"skeleton title\"", html);
    }
}
