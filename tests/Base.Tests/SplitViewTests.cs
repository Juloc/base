using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The list beside its opened entry (<see cref="SplitView"/>, <see cref="SplitList"/>, decision 929): the markup of both sides, the chosen row, the entry alone, ids and anchors, and the size of a page of 50 rows.</summary>
public class SplitViewTests
{
    private static readonly (string, string)[] Words = [("t.list", "Inbox"), ("split.unread", "Unread"), ("pager.more", "Load more"), ("common.next", "Next"), ("pager.loading", "Loading"), ("pager.failed", "Could not load."), ("pager.retry", "Try again"), ("t.att", "Attachment")];

    private static string R(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(Words), "tok", null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static SplitView View(IEnumerable<SplitRow> rows, string? more = null) => new(
        new SplitPane(new SplitList("/mail?f=a&b=1", "t.list", rows) { MoreHref = more }) { TitleKey = "t.list", Bar = new Text("search") },
        new SplitPane(new Text("the mail")) { Title = "Re <x>" });

    [Fact]
    public void Both_sides_have_their_heading_bar_and_scrolling_body()
    {
        var html = R(View([new SplitRow("1", "/mail/1", "Ann", "18:37")], more: "/mail?after=1"));
        Assert.Matches("^<div class=\"split-view two\"><section class=\"split-pane split-side\" aria-label=\"Inbox\"><h2 class=\"split-title\">Inbox</h2><div class=\"split-bar\">search</div><div class=\"split-scroll\"><ul class=\"list card split-list\" id=\"rows-[0-9a-f]{12}\" aria-label=\"Inbox\">", html);
        Assert.Contains("<div class=\"split-pane split-entry\"><div class=\"split-title\" aria-hidden=\"true\">Re &lt;x&gt;</div><div class=\"split-scroll\">the mail</div></div></div>", html);
        Assert.Matches("<b-pager data-back=\"/mail\\?f=a&amp;b=1\" data-into=\"(rows-[0-9a-f]{12})\" data-whole=\"\\1\"><div class=\"pager\"><a class=\"btn ghost wide pager-go\" href=\"/mail\\?after=1\" rel=\"next\">Load more</a>", html);
        Assert.Contains("<b-splitlist data-list=\"/mail?f=a&amp;b=1\"></b-splitlist></div>", html);      // after the rows and the "more" link, inside the scrolling body
    }

    [Fact]
    public void The_chosen_and_the_unread_row_say_so_and_marks_have_words()
    {
        var html = R(View([
            new SplitRow("1", "/mail/1", "Ann", "18:37") { Current = true, Line = "Subject", Third = "Start of the text", Lead = new Avatar("Ann") },
            new SplitRow("2", "/mail/2", "Bea", "Sat") { Unread = true, Marks = [new(Ic.Folder, "t.att")] },
        ]));
        Assert.Single(Regex.Matches(html, "aria-current=\"true\""));
        Assert.Matches("<li id=\"row-1\"><a class=\"row wrap\" href=\"/mail/1#row-1\" aria-current=\"true\"", html);
        Assert.Contains("<span class=\"rm\">Subject</span><span class=\"rm split-third\">Start of the text</span>", html);
        Assert.Contains("<span class=\"split-who unread\">Bea</span><span class=\"sr-only\">Unread</span>", html);
        Assert.Contains("<span class=\"split-mark\" title=\"Attachment\">", html);
        Assert.Contains("<span class=\"split-when unread\">Sat</span>", html);
        Assert.Contains("<span class=\"split-who\">Ann</span><span class=\"split-when\">18:37</span>", html);
    }

    [Fact]
    public void Without_a_list_only_the_entry_is_written_and_no_script_is_asked_for()
    {
        var uses = new PageUses();
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(Words), "tok", null, uses);
        new SplitView(null, new SplitPane(new Text("the mail"))).Write(ref h);
        Assert.Equal("<div class=\"split-view\"><div class=\"split-pane split-entry\"><div class=\"split-scroll\">the mail</div></div></div>", Encoding.UTF8.GetString(buffer.WrittenSpan));
        Assert.DoesNotContain("c/SplitList.first.js", uses.Files);
    }

    [Fact]
    public void A_narrow_form_stands_beside_the_panes_and_only_with_a_list()
    {
        var html = R(new SplitView(new SplitPane(new Text("the list")), new SplitPane(new Text("the entry"))) { Narrow = new Text("the small form") });
        Assert.StartsWith("<div class=\"split-view two has-narrow\"><div class=\"split-narrow\">the small form</div>", html);
        Assert.DoesNotContain("small form", R(new SplitView(null, new SplitPane(new Text("the entry"))) { Narrow = new Text("the small form") }));
    }

    [Fact]
    public void A_heading_can_be_a_swapped_part_and_a_list_can_keep_its_place()
    {
        var html = R(new SplitView(new SplitPane(new Pager("/a?after=1") { Back = "agenda:1", Keep = true, Into = "days" }), new SplitPane(new Text("x")) { Title = "Yoga", TitlePart = "head" }));
        Assert.Contains("<div class=\"split-title\" aria-hidden=\"true\" data-swap=\"head\">Yoga</div>", html);
        Assert.Contains("<b-pager data-back=\"agenda:1\" data-keep=\"\" data-into=\"days\"", html);
        Assert.DoesNotContain("data-keep", R(new Pager("/a?after=1")));
    }

    [Fact]
    public void Ids_and_anchors_are_encoded_and_the_rows_are_plain_links()
    {
        var html = R(View([new SplitRow("a b\"<", "/mail/1?q=1", "Ann", "x"), new SplitRow("2", "/mail/2#own", "Bea", "y")]));
        Assert.Contains("id=\"row-a b&quot;&lt;\"", html);
        Assert.Contains("href=\"/mail/1?q=1#row-a%20b%22%3C\"", html);
        Assert.Contains("href=\"/mail/2#own\"", html);      // an address that has its own anchor keeps it
        Assert.DoesNotMatch(@"\sstyle=|\son[a-z]+=", html);
        Assert.Equal("row-7", SplitList.Anchor("7"));
    }

    [Fact]
    public void A_page_of_fifty_rows_with_three_lines_is_well_inside_the_budget()
    {
        var rows = Enumerable.Range(0, 50).Select(i => new SplitRow($"{Guid.Empty}{i}", $"/mail/{Guid.Empty}{i}", "A sender with a long name", "18:37")
        {
            Lead = new Avatar("A"), Line = "A subject of the usual length here", Third = new string('t', 120), Unread = true, Marks = [new(Ic.Folder, "t.att")],
        });
        Assert.InRange(Encoding.UTF8.GetByteCount(R(View(rows))), 1, 70_000);
    }

    [Fact]
    public void Only_the_first_script_is_classic_and_the_parts_own_css_holds_the_rules()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "SplitView", "SplitView.css");          // a file of its own: only a page with a SplitView links it
        foreach (var rule in new[] { ".split-side { display: none; }", "@media (min-width: 1280px)", "body:has(.split-view.two) .actions-dock { max-width: 720px; }", "grid-template-columns: clamp(360px, var(--split-start, 34%), 620px) minmax(0, 1fr)" })
            Assert.Contains(rule, css);
        Assert.Contains("!file.EndsWith(\".first.js\"", File.ReadAllText(Repo.Path_("src", "Base.Ui", "PageDocument.cs")));
    }

    [Theory]
    [InlineData(SplitDivider.Side, "two", "side", "vertical", "Width of the list")]
    [InlineData(SplitDivider.Below, "below", "below", "horizontal", "Height of the list")]
    public void With_a_divider_a_separator_stands_between_the_two_and_the_scripts_are_asked_for(SplitDivider way, string look, string arrange, string orientation, string name)
    {
        var view = new SplitView(new SplitPane(new Text("list")), new SplitPane(new Text("entry"))) { Divider = way };
        var uses = new PageUses();
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts([("split.resize_side", "Width of the list"), ("split.resize_below", "Height of the list")]), "tok", null, uses);
        view.Write(ref h);
        Assert.Equal($"<div class=\"split-view {look} resizable\"><section class=\"split-pane split-side\"><div class=\"split-scroll\">list</div></section>"
            + $"<b-splitdivider class=\"split-divider\" role=\"separator\" tabindex=\"0\" aria-orientation=\"{orientation}\" aria-label=\"{name}\" data-arrange=\"{arrange}\"></b-splitdivider>"
            + "<div class=\"split-pane split-entry\"><div class=\"split-scroll\">entry</div></div></div>", Encoding.UTF8.GetString(buffer.WrittenSpan));
        Assert.Contains("c/SplitDivider.first.js", uses.Files);          // before the first paint
        Assert.Contains("c/SplitDivider.js", uses.Files);
    }

    [Fact]
    public void Without_a_divider_or_without_a_list_nothing_changes()
    {
        var uses = new PageUses();
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(Words), "tok", null, uses);
        new SplitView(new SplitPane(new Text("list")), new SplitPane(new Text("entry"))).Write(ref h);
        Assert.Equal("<div class=\"split-view two\"><section class=\"split-pane split-side\"><div class=\"split-scroll\">list</div></section><div class=\"split-pane split-entry\"><div class=\"split-scroll\">entry</div></div></div>",
            Encoding.UTF8.GetString(buffer.WrittenSpan));
        Assert.DoesNotContain(uses.Files, f => f.Contains("SplitDivider", StringComparison.Ordinal));
        new SplitView(null, new SplitPane(new Text("entry"))) { Divider = SplitDivider.Side }.Write(ref h);
        Assert.DoesNotContain(uses.Files, f => f.Contains("SplitDivider", StringComparison.Ordinal));
    }

    /// <summary>A pane may hold other parts above the rows with a current entry of their own (tabs): the place is kept for the row of the list, never for those.</summary>
    [Fact]
    public void The_place_of_the_list_is_measured_at_its_own_current_row() =>
        Assert.Contains("box.querySelector('.split-list [aria-current]')", Repo.Read("src", "Base.Ui", "Components", "SplitView", "SplitList.first.js"));

    [Fact]
    public void The_limits_of_the_divider_are_the_same_in_the_stylesheet_and_the_script()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "SplitView", "SplitView.css");
        Assert.Contains("clamp(320px, var(--split-side, clamp(360px, var(--split-start, 34%), 620px)), max(320px, 100% - 480px - var(--s5)))", css);
        Assert.Contains("clamp(200px, var(--split-below, 40%), max(200px, 100% - 200px - var(--s5)))", css);
        Assert.Contains("@media (min-width: 1280px) and (min-height: 700px)", css);
        Assert.Contains("const LEAST = { side: [320, 480], below: [200, 200] };", Repo.Read("src", "Base.Ui", "Components", "SplitView", "SplitDivider.js"));
    }

    [Fact]
    public void The_view_fills_the_height_in_a_window_of_the_desktop_too()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "SplitView", "SplitView.css");
        Assert.Contains(".shell:not(.topbar):has(> .shell-body > .shell-main > .page > .split-view.two) { height: 100dvh; position: relative; overflow: clip; }", css);
        Assert.DoesNotMatch(@"\.in-desk\):has\([^{]*\{[^}]*height: 100dvh", css);          // a window left out collapsed both sides to their first line
    }

    [Fact]
    public void Beside_the_list_the_pages_way_back_is_not_drawn_so_it_cannot_be_focused_either()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "SplitView", "SplitView.css");
        Assert.Contains(".shell:has(.split-view.two) .shell-main > .page-head .page-back { display: none; }", css[css.IndexOf("@media (min-width: 1280px)", StringComparison.Ordinal)..]);
    }

    private static string Whole(IComponent c, PageUses? uses = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts([("t.today", "Today"), ("t.old", "Older"), ("bar.actions", "Actions"), ("bar.more", "More"), ("filterbar.title", "Filter"), ("filterbar.apply", "Apply"), ("viewswitch.label", "View"), ("common.search", "Search")]), "tok", null, uses);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void The_forms_write_their_classes_the_line_and_the_frames_marks()
    {
        var view = new SplitView(new SplitPane(new Text("list")) { Title = "Inbox" }, new SplitPane(new Text("mail")) { Title = "Re", Line = new Text("4 <mails>") }) { Look = SplitLook.Open };
        Assert.Equal("<div class=\"split-view two split-open\"><section class=\"split-pane split-side\" aria-label=\"Inbox\"><h2 class=\"split-title\">Inbox</h2><div class=\"split-scroll\">list</div></section>"
            + "<div class=\"split-pane split-entry split-lined\"><div class=\"split-title\" aria-hidden=\"true\">Re</div><div class=\"split-scroll\"><div class=\"split-line\">4 &lt;mails&gt;</div>mail</div></div></div>", Whole(view));
        Assert.Equal(PageMarks.SplitTitle | PageMarks.SplitLine, ((IMarksFrame)view).Marks);
    }

    [Fact]
    public void A_part_at_the_end_of_the_title_line_is_written_beside_the_title_and_linked_only_then()
    {
        var uses = new PageUses();
        var view = new SplitView(null, new SplitPane(new Text("mail")) { Title = "Re", TitleEnd = new Text("end") });
        Assert.Equal("<div class=\"split-view\"><div class=\"split-pane split-entry split-ended\"><div class=\"split-title\" aria-hidden=\"true\">Re</div><div class=\"split-end\">end</div><div class=\"split-scroll\">mail</div></div></div>", Whole(view, uses));
        Assert.Contains("c/SplitEnd.css", uses.Files);
        Assert.Equal(PageMarks.SplitLine, ((IMarksFrame)view).Marks);
        var plain = new PageUses();
        Whole(new SplitView(null, new SplitPane(new Text("mail")) { Title = "Re" }), plain);
        Assert.DoesNotContain("c/SplitEnd.css", plain.Files);
    }

    [Fact]
    public void A_view_switch_stands_on_its_own_with_its_own_address_and_a_bar_may_lead_its_switch_elsewhere()
    {
        var views = new ViewSwitch("way", "off", new("right", "t.today", Ic.PaneRight), new("off", "t.old", Ic.PaneOff));
        var alone = Whole(views.At("/mail/7?way=off&q=a#top"));
        Assert.StartsWith("<div class=\"view-switch\" role=\"group\"", alone);
        Assert.Contains("href=\"/mail/7?q=a&amp;way=right#top\"", alone);
        Assert.Contains("href=\"/mail/7?way=off\" ", Whole(views.At("/mail/7")));
        var bar = Whole(new FilterBar("t.today", "/mail", []) { Views = views, ViewsAddress = "/mail/7" });
        Assert.Contains("href=\"/mail/7?way=right\"", bar);
        Assert.Contains("action=\"/mail\"", bar);
    }

    [Fact]
    public void A_key_that_stands_only_below_1280_says_so_and_links_the_rule()
    {
        var uses = new PageUses();
        var html = Whole(new LinkButton("/x", "t.today", ButtonKind.Quiet) { IconName = Ic.Left, Below = 1280 }, uses);
        Assert.StartsWith("<a class=\"btn ghost below-1280\" href=\"/x\">", html);
        Assert.Contains("c/OnlyAt.css", uses.Files);
        var none = new PageUses();
        Assert.StartsWith("<a class=\"btn ghost\" href=\"/x\">", Whole(new LinkButton("/x", "t.today", ButtonKind.Quiet) { IconName = Ic.Left }, none));
        Assert.DoesNotContain("c/OnlyAt.css", none.Files);
        Assert.Throws<ArgumentOutOfRangeException>(() => new LinkButton("/x", "t.today") { Below = 900 });
    }

    [Fact]
    public void Only_the_open_look_links_the_cards_by_day()
    {
        var open = new PageUses();
        Whole(new SplitView(null, new SplitPane(new Text("l"))) { Look = SplitLook.Open }, open);
        Assert.Contains("c/SplitDays.css", open.Files);
        var card = new PageUses();
        Whole(new SplitView(null, new SplitPane(new Text("l"))), card);
        Assert.DoesNotContain("c/SplitDays.css", card.Files);
    }

    [Fact]
    public void A_list_outside_a_split_view_links_its_own_stylesheet()
    {
        var uses = new PageUses();
        Whole(new SplitList("/mail", "t.today", [new("1", "/mail/1", "Ann", "x")]), uses);
        Assert.Contains("c/SplitView.css", uses.Files);
    }

    [Fact]
    public void A_list_page_names_its_column_and_shows_the_list_where_there_is_room_for_one()
    {
        SplitPane List() => new(new Text("list")) { Title = "Inbox" };
        var none = new SplitPane(new Text("choose one"));
        var page = new SplitView(List(), none) { Alone = SplitAlone.List };
        Assert.StartsWith("<div class=\"split-view two narrow-list\">", Whole(page));
        Assert.Equal(PageMarks.SplitTitle, ((IMarksFrame)page).Marks);
        Assert.Equal(PageMarks.SplitTitle, ((IMarksFrame)new SplitView(List(), none) { Look = SplitLook.Open }).Marks);
        Assert.Equal(PageMarks.None, ((IMarksFrame)new SplitView(List(), none)).Marks);          // as before
        Assert.Equal(PageMarks.None, ((IMarksFrame)new SplitView(List(), none) { Alone = SplitAlone.List, Divider = SplitDivider.Below }).Marks);          // the stylesheet's :has() does it there
        // the entry is not shown on a narrow screen: its line says nothing to the frame
        Assert.Equal(PageMarks.SplitTitle, ((IMarksFrame)new SplitView(List(), new SplitPane(new Text("m")) { Title = "Re", Line = new Text("l") }) { Alone = SplitAlone.List }).Marks);
        Assert.Equal("<div class=\"split-view\"><div class=\"split-pane split-entry\"><div class=\"split-scroll\">m</div></div></div>", Whole(new SplitView(null, new SplitPane(new Text("m"))) { Alone = SplitAlone.List }));
    }

    [Fact]
    public void A_group_is_a_heading_item_before_its_first_row_only()
    {
        SplitRow Row(string id, Base.Ui.Words? group) => new(id, "/mail/" + id, "Ann", "x") { Group = group };
        var html = Whole(new SplitList("/mail", "t.today", [Row("1", Base.Ui.Words.Key("t.today")), Row("2", Base.Ui.Words.Key("t.today")), Row("3", Base.Ui.Words.Data("May <2026>")), Row("4", Base.Ui.Words.Data("May <2026>")), Row("5", null), Row("6", Base.Ui.Words.Key("t.old"))]));
        Assert.Equal(["Today", "May &lt;2026&gt;", "Older"], Regex.Matches(html, "<li class=\"split-group\"><h3>(.*?)</h3></li>").Select(m => m.Groups[1].Value));
        Assert.Matches("<li class=\"split-group\"><h3>Today</h3></li><li id=\"row-1\">", html);
        Assert.DoesNotContain("split-group", Whole(new SplitList("/mail", "t.today", [Row("1", null)])));
    }

    [Fact]
    public void The_next_rows_do_not_begin_the_heading_that_stands_last_again() =>
        Assert.Contains("rows[0]?.matches('li.split-group')", Repo.Read("src", "Base.Ui", "Components", "Pager", "Pager.js"));

    [Fact]
    public void A_row_that_cannot_be_chosen_has_no_box_and_the_rows_id_is_the_lists()
    {
        var html = Whole(new SplitList("/mail", "t.today", [new("7", "/mail/7", "Ann", "x"), new("8", "/mail/8", "Bea", "x") { Choosable = false }]) { Gestures = new RowGestures("sel") });
        Assert.Contains("value=\"7\" form=\"sel\"", html);
        Assert.DoesNotContain("value=\"8\"", html);
        Assert.Contains("<ul class=\"list card split-list\" id=\"" + SplitList.RowsId("/mail") + "\"", html);
    }

    [Fact]
    public void Gestures_give_every_row_a_box_of_the_form_and_write_the_grounds_in_templates()
    {
        var uses = new PageUses();
        var list = new SplitList("/mail", "t.today", [new("7", "/mail/7", "Ann <x>", "x")])
        {
            Gestures = new RowGestures("sel") { Right = new("archive", "t.today"), Left = new("trash", "t.old", SwipeTone.Danger) },
        };
        var html = Whole(list, uses);
        Assert.Contains(" data-gestures data-swipes>", html);
        Assert.Contains("<li id=\"row-7\"><input type=\"checkbox\" class=\"rg-tick\" name=\"m\" value=\"7\" form=\"sel\" aria-label=\"Ann &lt;x&gt;\"><a class=\"row wrap\"", html);
        Assert.Matches("</ul><b-rowgestures data-list=\"rows-[0-9a-f]{12}\" data-form=\"sel\" data-act=\"do\" hidden(=\"\")?>"
            + "<template data-side=\"right\" data-value=\"archive\"><span class=\"rg-under rg-right rg-accent\" aria-hidden=\"true\"><span>Today</span></span></template>"
            + "<template data-side=\"left\" data-value=\"trash\"><span class=\"rg-under rg-left rg-danger\" aria-hidden=\"true\"><span>Older</span></span></template></b-rowgestures>", html);
        Assert.Contains("c/RowGestures.js", uses.Files);
        var plain = Whole(new SplitList("/mail", "t.today", [new("7", "/mail/7", "Ann", "x")]));
        Assert.DoesNotContain("gestures", plain);
        Assert.DoesNotContain("checkbox", plain);
    }

    [Fact]
    public void A_view_switch_as_a_menu_is_one_key_with_the_present_sign_and_a_check_at_the_present_view()
    {
        ViewSwitch Views(bool menu, int below = 0) => new("way", "below", new("right", "t.today", Ic.PaneRight), new("below", "t.old", Ic.PaneBelow)) { AsMenu = menu, HideBelow = below };
        string Bar(ViewSwitch v) => Whole(new FilterBar("t.today", "/mail", []) { Views = v });
        var html = Bar(Views(true, 1280));
        Assert.Contains("<div class=\"view-menu view-from-1280\"><b-menu>", html);
        Assert.Matches("<summary class=\"btn[^\"]*field-h[^\"]*\"[^>]*><svg[^>]*><use href=\"[^\"]*#pane-below\"", html);
        Assert.Matches("<a class=\"menu-item\" href=\"/mail\\?way=below\" aria-current=\"true\"><svg.*?</svg><span class=\"grow\">Older</span><svg[^>]*><use href=\"[^\"]*#check\"", html);
        Assert.DoesNotContain("view-switch", html);
        Assert.Contains("<div class=\"view-switch\" role=\"group\"", Bar(Views(false)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Views(true, 800));
    }

    [Fact]
    public void A_bar_under_writes_the_dock_where_the_app_puts_it_and_only_when_it_is_added_to_the_page()
    {
        var bar = new ActionBar(null, null, new LinkButton("/mail/new", "t.today", ButtonKind.Primary), new Button("t.old", ButtonKind.QuietDanger)) { Pill = true, Place = ActionPlace.Under };
        Assert.Throws<InvalidOperationException>(() => Whole(bar.Here));
        Assert.Throws<InvalidOperationException>(() => Whole(new ActionBar(null, null).Here));
        bar.Registered = true;
        Assert.Equal("", Whole(bar.Here));          // no dock in this frame: the head and the top bar have the keys
        bar.Dock = PageActions.Of([bar]);
        var html = Whole(bar.Here);
        Assert.StartsWith("<div class=\"action-bar float-bar action-pill actions-dock under\"", html);
        Assert.Contains("bar-del", html);          // the red delete key stands as in the frame's dock
        Assert.DoesNotContain("pill-", html);
    }

    [Fact]
    public void A_pill_with_signs_when_narrow_stands_in_its_column_with_the_step_its_words_need()
    {
        ActionBar Bar(bool icons, int keys) => new(null, null, [new LinkButton("/r", "t.today", ButtonKind.Primary) { IconName = Ic.Reply },
            .. Enumerable.Range(0, keys).Select(i => (IComponent)new LinkButton("/k" + i, "t.old", ButtonKind.Quiet) { IconName = Ic.Archive, IconOnly = i == 0 }),
            new Button("t.old", ButtonKind.QuietDanger) { IconName = Ic.Trash }]) { Pill = true, Place = ActionPlace.Under, IconsWhenNarrow = icons };
        string Write(ActionBar bar, PageUses uses) { bar.Registered = true; bar.Dock = PageActions.Of([bar]); return Whole(bar.Here, uses); }
        var uses = new PageUses();
        var html = Write(Bar(true, 5), uses);
        // 18 + reply 112 + one sign 54 + four keys 4 x 112 + delete 122 = 754, the next step of 40
        Assert.StartsWith("<div class=\"pill-col\"><div class=\"action-bar float-bar action-pill actions-dock under pill-icons pn-760\"", html);
        Assert.Contains("c/PillIcons.css", uses.Files);
        Assert.Matches("<a class=\"btn go top-act dock-act top-main\" href=\"/r\" title=\"Today\">", html);
        Assert.Contains("class=\"btn ghost top-act dock-act pill-icon\" href=\"/k0\"", html);
        Assert.Contains("<span class=\"act-label\">Older</span>", html);          // the name stays for a screen reader
        var none = new PageUses();
        var plain = Write(Bar(false, 5), none);
        Assert.DoesNotContain("pill-", plain);
        Assert.DoesNotContain("title=\"Today\"", plain);
        Assert.DoesNotContain("c/PillIcons.css", none.Files);
    }
}
