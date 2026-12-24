using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary><see cref="GroupColumns"/> and <see cref="TaskRow"/>, and what <see cref="TickCell"/> does with Mark, Calm and Dialog.</summary>
public class GroupColumnsTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Base.Web.Catalogue.Catalogue).Assembly);

    private static (string Html, IReadOnlyList<string> Files) Render(IComponent c)
    {
        var uses = new PageUses();
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, uses);
        c.Write(ref h);
        return (Encoding.UTF8.GetString(buffer.WrittenSpan), uses.Files);
    }

    private static TickCell Cell() => new("Water", "/items/2", "/items/2/done", "catalog.p7a.tick.named");

    [Fact]
    public void A_group_is_an_open_details_with_its_head_and_rows_and_the_add_key_outside_the_summary()
    {
        var (html, files) = Render(new GroupColumns("catalog.nav.open", [
            new ColumnGroup("<k>", new Text("Today <x>"), [new TaskRow(Cell(), new Text("END"))]) { Sub = new Text("Thu"), Count = 1, Add = new Text("ADD"), Danger = true },
        ]));
        Assert.Contains("data-gc=\"&lt;k&gt;\"", html);
        Assert.Contains("gc-danger has-add", html);
        Assert.Contains("<details class=\"gc-fold\" open>", html);
        Assert.Contains("<h2 class=\"gc-title\">Today &lt;x&gt;</h2>", html);
        Assert.Contains("<span class=\"gc-count\">1</span>", html);
        Assert.Contains("</details><span class=\"gc-add\">ADD</span></section>", html);
        Assert.Contains("<li class=\"task-li\"><div class=\"row task-row\">", html);
        Assert.Contains("<span class=\"task-end\">END</span>", html);
        Assert.Contains("<b-groupcols data-key=\"catalog.nav.open\"></b-groupcols></div>", html);
        Assert.Contains("c/GroupColumns.first.js", files);
    }

    [Fact]
    public void The_foot_starts_folded_and_an_empty_group_says_so()
    {
        var html = Render(new GroupColumns("catalog.nav.open", [new ColumnGroup("a", new Text("A"), []) { EmptyKey = "catalog.nav.done" }])
        { Foot = new ColumnGroup("done", new Text("Done"), [new TaskRow(Cell())]) }).Html;
        Assert.Contains("<li class=\"gc-none\">", html);
        Assert.Contains("gc-foot\" data-gc=\"done\"><details class=\"gc-fold\"><summary", html);
        Assert.DoesNotContain("task-end", html);
        var open = Render(new GroupColumns("catalog.nav.open", []) { Foot = new ColumnGroup("done", new Text("Done"), []) { Open = true } }).Html;
        Assert.Contains("<details class=\"gc-fold\" open>", open);
    }

    [Fact]
    public void Without_the_new_inits_the_cell_is_what_it_was()
    {
        var (html, files) = Render(Cell());
        Assert.DoesNotContain("calm", html);
        Assert.DoesNotContain("data-dialog", html);
        Assert.DoesNotContain("c/TickCalm.css", files);
    }

    [Fact]
    public void A_mark_stands_in_place_of_the_ring_without_a_form()
    {
        var (html, files) = Render(new TickCell("Dentist", "/a", "/a/done", "catalog.p7a.tick.named") { Mark = Ic.Calendar });
        Assert.StartsWith("<span class=\"tick-cell\"><span class=\"tick-mark\" aria-hidden=\"true\">", html);
        Assert.DoesNotContain("<form", html);
        Assert.DoesNotContain("tick-button", html);
        Assert.Contains("c/TickCalm.css", files);
    }

    [Fact]
    public void A_calm_line_has_no_icons_and_no_badges_and_a_dialog_link_says_so()
    {
        var (html, files) = Render(new TickCell("Pay", "/a", "/a/done", "catalog.p7a.tick.named")
        {
            Calm = true, Dialog = true,
            Meta = [new("Mon", Ic.Calendar, TickPartKind.Late), new("18:00", Ic.Clock, TickPartKind.Accent), new("<Home>", Ic.Folder, TickPartKind.Label, 2)],
        });
        Assert.Contains("<span class=\"tick-sub\"><span class=\"late-text\">Mon</span><span class=\"tm\">18:00</span><span>&lt;Home&gt;</span></span>", html);
        Assert.Contains("href=\"/a\" data-dialog>", html);
        Assert.Contains("c/DialogHost.js", files);
    }

    [Fact]
    public void An_opened_task_has_its_facts_as_keys_that_open_dialogs_and_its_steps_with_their_ticks()
    {
        var (html, files) = Render(new TaskSheet(
            [TaskSheet.Steps([new TaskStep("Draft <x>", false, "/w", "catalog.p7a.tick.named") { Fields = [("do", "tick")], Drop = new Text("X") }, new TaskStep("Read", true)])],
            [new TaskFact(Ic.Calendar, "whenpick.day_label", new Text("Today"), "/move?id=1&x=2"), new TaskFact(Ic.Clock, "whenpick.time_label", new Text("09:00"))]));
        Assert.Contains("<a class=\"ts-fact\" href=\"/move?id=1&amp;x=2\" data-dialog>", html);
        Assert.Contains("<div class=\"ts-fact\">", html);                       // no address: nothing to press
        Assert.Contains("<span class=\"ts-words\">Draft &lt;x&gt;</span>X</li>", html);
        Assert.Contains("name=\"do\" value=\"tick\"", html);
        Assert.Contains("<li class=\"ts-step done\"><span class=\"ts-mark\">", html);
        Assert.Contains("c/TaskSheet.css", files);
        Assert.Contains("c/DialogHost.js", files);
    }
}
