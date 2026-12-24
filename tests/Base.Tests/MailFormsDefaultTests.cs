using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The forms of decision 1045 are switched on by the page that wants them: without the new properties a <see cref="FilterBar"/>, an <see cref="ActionBar"/>, a <see cref="SplitView"/>, a <see cref="SplitList"/> and a <see cref="LinkButton"/> write none of their classes and link none of their files.</summary>
public class MailFormsDefaultTests
{
    private static readonly string[] Classes = ["key-word", "fbar on-ask", "kept", "#list-bar-search", "split-end", "pill-col", "pill-icons", "pn-", "below-1280"];
    private static readonly string[] Files = ["c/FilterKeyWord.css", "c/FilterAsk.css", "c/SplitEnd.css", "c/PillIcons.css", "c/OnlyAt.css"];

    private static string Write(IComponent c, PageUses uses)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts([("t.a", "Alpha"), ("bar.actions", "Actions"), ("bar.more", "More"), ("bar.selected", "selected"), ("bar.clear", "Clear"), ("filterbar.title", "Filter"), ("filterbar.apply", "Apply"), ("viewswitch.label", "View"),
            ("common.search", "Search"), ("common.close", "Close"), ("common.back", "Back"), ("split.unread", "Unread"), ("filterbar.clear", "Clear {name}"), ("toolbar.active", "Active"), ("toolbar.remove", "Remove {name}")]), "tok", null, uses);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void Without_the_new_properties_nothing_is_written_or_linked_for_them()
    {
        var uses = new PageUses();
        IComponent[] keys = [new LinkButton("/r", "t.a", ButtonKind.Primary) { IconName = Ic.Reply }, new LinkButton("/n", "t.a", ButtonKind.Quiet) { IconName = Ic.Left, IconOnly = true }, new Button("t.a", ButtonKind.QuietDanger) { IconName = Ic.Trash }];
        var bar = new ActionBar(null, null, keys) { Pill = true, Place = ActionPlace.Under };
        bar.Registered = true;
        bar.Dock = PageActions.Of([bar]);
        var views = new ViewSwitch("way", "right", new("right", "t.a", Ic.PaneRight), new("off", "t.a", Ic.PaneOff));
        var html = Write(new FilterBar("t.a", "/mail", [FilterItem.Toggle("u", "t.a", false)]) { Views = views, SearchValue = "x" }, uses)
            + Write(bar, uses) + Write(bar.Here, uses) + Write(keys[1], uses)
            + Write(new SplitView(new SplitPane(new SplitList("/mail", "t.a", [new("1", "/mail/1", "Ann", "x")])) { Title = "Inbox" }, new SplitPane(new Text("m")) { Title = "Re" }), uses);
        Assert.All(Classes, c => Assert.DoesNotContain(c, html));
        Assert.All(Files, f => Assert.DoesNotContain(f, uses.Files));
        Assert.DoesNotContain("c/SplitDays.css", uses.Files);
        Assert.Equal("<a class=\"btn ghost icon-only\" href=\"/n\" aria-label=\"Alpha\" title=\"Alpha\"><svg", Write(keys[1], new PageUses()).Split(" class=\"icon", 2)[0]);
        Assert.Equal("<div class=\"split-view\"><div class=\"split-pane split-entry\"><div class=\"split-title\" aria-hidden=\"true\">Re</div><div class=\"split-scroll\">m</div></div></div>",
            Write(new SplitView(null, new SplitPane(new Text("m")) { Title = "Re" }), new PageUses()));
    }
}
