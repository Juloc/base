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

    [Fact]
    public void Columns_that_scroll_for_themselves_say_so_and_the_others_are_what_they_were()
    {
        var (html, files) = Render(new GroupColumns("catalog.nav.open", []) { Fill = true });
        Assert.Contains("<div class=\"gcols-box fill\">", html);
        Assert.Contains("c/GroupFill.css", files);
        var plain = Render(new GroupColumns("catalog.nav.open", []));
        Assert.DoesNotContain("fill", plain.Html);
        Assert.DoesNotContain("c/GroupFill.css", plain.Files);
    }

    [Fact]
    public void A_task_with_acts_and_words_has_its_keys_above_and_fields_that_save_themselves()
    {
        var (html, files) = Render(new TaskSheet([TaskSheet.Heading("catalog.nav.open"), TaskSheet.NewStep("/w", "title", "catalog.nav.open", 200, focus: true, ("do", "add"))], [new TaskFact(Ic.Calendar, "whenpick.day_label", new Text("Mon")) { Danger = true }])
        {
            Acts = [new Text("DONE")], LastAct = new Text("GONE"),
            Title = new TaskWords("/w", "value", "Pay <x>", "catalog.nav.open", 200) { Fields = [("do", "title")] },
            Note = new TaskWords("/w", "value", "", "catalog.nav.open", 2000),
        });
        Assert.Contains("<b-tasksheet class=\"task-sheet words\" data-rest=\"\"><div class=\"ts-acts\">DONE<span class=\"ts-last\">GONE</span></div>", html);
        Assert.Contains("<form class=\"ts-edit\" method=\"post\" action=\"/w\" data-autosave=\"\">", html);
        Assert.Contains("maxlength=\"200\"", html);
        Assert.Contains(">\nPay &lt;x&gt;</textarea>", html);
        Assert.Contains("class=\"ts-note\"", html);
        Assert.Contains(" autofocus></form>", html);
        Assert.Contains("ts-value late-text", html);
        Assert.DoesNotContain("\"ts-head\"", html);
        var star = Render(new TaskSheet([], []) { Title = new TaskWords("/w", "value", "Pay", "catalog.nav.open", 200), TitleEnd = new Text("STAR") }).Html;
        Assert.Contains("<div class=\"ts-head\"><form class=\"ts-edit\"", star);
        Assert.Contains("<div class=\"ts-end\">STAR</div></div>", star);
        Assert.DoesNotContain("c/TaskKeys.css", files);                       // only a sheet with three keys needs their narrow form
        Assert.Contains("c/TaskKeys.css", Render(new TaskSheet([], []) { Acts = [new Text("A"), new Text("B"), new Text("C")] }).Files);
        Assert.Contains("c/TaskSheet.js", files);
        Assert.Contains("c/AutoSave.js", files);
    }

    [Fact]
    public void A_choice_at_once_is_a_key_per_row_that_posts_its_value()
    {
        var (html, files) = Render(new CheckList("day", "whenpick.day_label", FormState.Empty, [new("0", null, true, "Today"), new("1", null, false, "<Tomorrow>")]) { AtOnce = true });
        Assert.Contains("<button class=\"once-row\" type=\"submit\" name=\"day\" value=\"0\" aria-current=\"true\"><span>Today</span><svg", html);
        Assert.Contains("value=\"1\"><span>&lt;Tomorrow&gt;</span></button>", html);
        Assert.DoesNotContain("<input", html);
        Assert.Contains("c/CheckAtOnce.css", files);
    }

    [Fact]
    public void A_dialog_as_a_sheet_has_no_empty_foot_and_its_cross_may_go_back()
    {
        var html = Render(new DialogCard("catalog.nav.open", "/back", [new Text("x")], [], []) { AsSheet = true, CrossGoesBack = true }).Html;
        Assert.Contains("like-sheet", html);
        Assert.DoesNotContain("sheet-foot", html);
        Assert.Contains("href=\"/back\"", html);
        Assert.Contains("data-dialog", html);
        var plain = Render(new DialogCard("catalog.nav.open", "/back", [new Text("x")], [], [])).Html;
        Assert.Contains("sheet-foot", plain);
        Assert.DoesNotContain("data-dialog", plain);
        Assert.Contains("sheet-foot", Render(new DialogCard("catalog.nav.open", "/back", [], [], [new Text("k")]) { AsSheet = true }).Html);
    }

    [Theory]
    [InlineData("de", "Do, 24. Dez")]
    [InlineData("en", "Thu, 24 Dec")]
    public void The_day_beside_a_column_has_no_full_stops_after_names_and_no_year(string language, string said)
    {
        Span<char> b = stackalloc char[Format.BufferSize];
        Assert.Equal(said, new string(b[..Format.Column(b, new DateOnly(2026, 12, 24), Real[language].Format)]));
    }

    [Fact]
    public void A_choice_that_may_be_empty_marks_nothing_and_has_a_plain_none_without_script()
    {
        var (html, files) = Render(new FormSegmented("what", "catalog.nav.open", FormState.Empty, [new("a", "", null, "A"), new("b", "", null, "B")]) { NoneKey = "markchoice.none" });
        Assert.Contains("<b-maybe><div class=\"mini\"", html);
        Assert.Contains("<label class=\"maybe-none\"><input type=\"radio\" name=\"what\" value=\"\" checked>", html);
        Assert.Contains("c/MaybeChoice.js", files);
        Assert.DoesNotContain("value=\"\" checked", Render(new FormSegmented("what", "catalog.nav.open", FormState.Empty, [new("a", "", null, "A"), new("b", "", null, "B")], "b") { NoneKey = "markchoice.none" }).Html);
        var plain = Render(new FormSegmented("what", "catalog.nav.open", FormState.Empty, [new("a", "", null, "A"), new("b", "", null, "B")]));
        Assert.DoesNotContain("maybe", plain.Html);
        Assert.DoesNotContain("c/MaybeChoice.js", plain.Files);
    }

    [Fact]
    public void A_folding_card_can_hold_a_choice_under_its_name_and_a_way_of_a_window_loads_into_it()
    {
        var card = Render(new FoldCard("catalog.nav.open", new Text("BODY")) { Under = new Text("UNDER") });
        Assert.Contains("fold-toggle has-under", card.Html);
        Assert.Contains("<div class=\"fold-under\">UNDER</div></summary>", card.Html);
        Assert.Contains("c/FoldUnder.css", card.Files);
        Assert.DoesNotContain("fold-under", Render(new FoldCard("catalog.nav.open", new Text("BODY"))).Html);
        var ways = Render(new Capsule("catalog.nav.open", new NavLink("/w?a", "catalog.nav.open", true) { Dialog = true }, new NavLink("/w?b", "catalog.nav.open")));
        Assert.Contains("href=\"/w?a\" aria-current=\"page\" data-dialog>", ways.Html);
        Assert.Contains("c/DialogHost.js", ways.Files);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(ways.Html, "data-dialog"));
    }

    [Fact]
    public void The_foot_of_a_sheet_has_its_one_key_wide_and_may_say_what_it_does()
    {
        var one = Render(new DialogCard("catalog.nav.open", "/b", [], [], [new Text("KEY")]) { AsSheet = true, FootLine = new Text("two of three") }).Html;
        Assert.Contains("<div class=\"sheet-foot one-key with-line\"><div class=\"sheet-foot-line\">two of three</div>", one);
        Assert.DoesNotContain("one-key", Render(new DialogCard("catalog.nav.open", "/b", [], [new Text("DEL")], [new Text("KEY")]) { AsSheet = true }).Html);
        Assert.DoesNotContain("one-key", Render(new DialogCard("catalog.nav.open", "/b", [], [], [new Text("KEY")])).Html);
    }

    [Fact]
    public void One_at_a_time_writes_its_words_escaped_its_keys_and_no_form()
    {
        var (html, files) = Render(new OneAtATime("Dry <tent>", new Text("9 months"), [new Text("K1"), new Text("K2")]) { Note = "<b>", At = new Text("1 of 2"), Under = [new Text("SKIP")] });
        Assert.Contains("<h2 class=\"oa-title\">Dry &lt;tent&gt;</h2>", html);
        Assert.Contains("<p class=\"oa-note\">&lt;b&gt;</p>", html);
        Assert.Contains("<div class=\"big-keys\">K1K2</div><div class=\"oa-under\">SKIP</div>", html);
        Assert.DoesNotContain("<form", html);
        Assert.Contains("c/BigKeys.css", files);
        Assert.DoesNotContain("oa-note", Render(new OneAtATime("x", new Text("y"), [])).Html);
    }
}
