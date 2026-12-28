using System.Buffers;
using System.Net;
using System.Text;
using Base.Ui;
using Base.Web;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>The parts of the updates pages (UpdateHead, UpdateHero, UpdateRow with UpdateList, StepTimeline): the view and its JSON, the states, what stays written in every state, and the poll script that writes class names and text only.</summary>
public class UpdatePartsTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Catalogue).Assembly);

    private static string Render(IComponent c, string language = "en")
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real[language], "tok", null, null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static TimelineStep Step(string key, string state, int seconds = 0, TimelineMeter? meter = null, params TimelineLine[] lines) => new(key, state, "What " + key, lines, seconds, meter);

    private static StepTimelineView View(string state, params string[] stepStates)
    {
        var steps = StepTimelineView.Keys.Select((k, i) => Step(k, stepStates[i], i * 10, k == "download" ? new TimelineMeter(30, 72, "MB") : null,
            new TimelineLine("a <b>line</b> of " + k, stepStates[i] == "done" ? "done" : stepStates[i] == "failed" ? "failed" : "wait"), new TimelineLine("second", "wait"))).ToArray();
        return new StepTimelineView(state, steps, "Result & words");
    }

    [Fact]
    public void A_timeline_view_goes_to_json_and_back_unchanged()
    {
        var view = View("running", "done", "running", "wait", "wait", "wait");
        var back = StepTimelineView.FromJson(view.ToJson());
        Assert.Equal(view.State, back.State);
        Assert.Equal(view.Result, back.Result);
        Assert.Equal(5, back.Steps.Count);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(view.Steps[i].Key, back.Steps[i].Key);
            Assert.Equal(view.Steps[i].State, back.Steps[i].State);
            Assert.Equal(view.Steps[i].What, back.Steps[i].What);
            Assert.Equal(view.Steps[i].Seconds, back.Steps[i].Seconds);
            Assert.Equal(view.Steps[i].Meter, back.Steps[i].Meter);
            Assert.Equal(view.Steps[i].Lines, back.Steps[i].Lines);
        }
        Assert.Equal(view.ToJson(), back.ToJson());
        Assert.Contains("\"meter\":null", view.ToJson());
        Assert.Contains("\"meter\":{\"done\":30,\"total\":72,\"unit\":\"MB\"}", view.ToJson());
    }

    [Fact]
    public void A_step_without_a_measured_time_shows_a_dash_in_the_page_and_in_the_poll_answer()
    {
        var steps = StepTimelineView.Keys.Select((k, i) => Step(k, "done", i) with { Untimed = i == 0 }).ToArray();
        var view = new StepTimelineView("done", steps, "ok");
        var html = Render(new StepTimeline(view, "/u/state"));
        Assert.Equal(1, Count(html, "class=\"ud-time muted\">\u2013<"));
        Assert.DoesNotContain(">0:00<", html); Assert.Contains(">0:01<", html);
        Assert.Equal(1, Count(view.ToJson(), "\"untimed\":true"));
        Assert.True(StepTimelineView.FromJson(view.ToJson()).Steps[0].Untimed);
        Assert.False(StepTimelineView.FromJson(view.ToJson()).Steps[1].Untimed);
        Assert.Contains("s.untimed === true", Repo.Read("src", "Base.Ui", "Components", "StepTimeline", "StepTimeline.js"));
    }

    [Fact]
    public void A_timeline_has_exactly_the_five_steps_in_order_and_known_states()
    {
        var ok = StepTimelineView.Keys.Select(k => Step(k, "wait")).ToArray();
        Assert.Throws<ArgumentException>(() => new StepTimelineView("running", ok[..4], ""));
        Assert.Throws<ArgumentException>(() => new StepTimelineView("running", [ok[1], ok[0], ok[2], ok[3], ok[4]], ""));
        Assert.Throws<ArgumentException>(() => new StepTimelineView("paused", ok, ""));
        Assert.Throws<ArgumentException>(() => new StepTimelineView("running", [Step("backup", "busy"), ok[1], ok[2], ok[3], ok[4]], ""));
        Assert.Throws<ArgumentException>(() => new StepTimelineView("running", [Step("backup", "wait", 0, null, new TimelineLine("x", "running")), ok[1], ok[2], ok[3], ok[4]], ""));
        Assert.Throws<ArgumentException>(() => new StepTimeline(View("ready", "wait", "wait", "wait", "wait", "wait"), "https://example.com/state"));
    }

    [Fact]
    public void The_states_of_steps_and_lines_become_classes_and_every_line_is_written_from_the_start()
    {
        var html = Render(new StepTimeline(View("running", "done", "running", "wait", "wait", "failed"), "/u/state"));
        Assert.Contains("<li class=\"ud-step ok\" data-step=\"backup\">", html);
        Assert.Contains("<li class=\"ud-step run\" data-step=\"download\" aria-current=\"step\">", html);
        Assert.Contains("<li class=\"ud-step wait\" data-step=\"install\">", html);
        Assert.Contains("<li class=\"ud-step fail\" data-step=\"check\">", html);
        Assert.Equal(10, Count(html, "<span class=\"ud-lm\""));            // two lines in each of the five steps, whatever the state
        Assert.Contains("<li class=\"ok\">", html); Assert.Contains("<li class=\"fail\">", html); Assert.Contains("<li class=\"wait\">", html);
        Assert.Contains("a &lt;b&gt;line&lt;/b&gt; of backup", html);        // a line is text, never markup (SEC-05)
        Assert.DoesNotContain("<b>line</b>", html);
        Assert.Contains("30 of 72 MB", html);
        Assert.Contains("class=\"ud-time muted\">0:00<", html); Assert.Contains(">0:10<", html); Assert.Contains(">\u2013<", html);   // a time per step, a dash for one that has not started
        Assert.Contains("<p class=\"ud-result\" role=\"status\">Result &amp; words</p>", html);
        Assert.DoesNotMatch(@"\sstyle\s*=", html);
    }

    [Fact]
    public void The_poll_address_and_the_refresh_belong_to_a_running_timeline_only()
    {
        var running = Render(new StepTimeline(View("running", "done", "running", "wait", "wait", "wait"), "/u/state"));
        Assert.Contains("data-poll=\"/u/state\"", running); Assert.Contains("<noscript><meta http-equiv=\"refresh\" content=\"3\"></noscript>", running);
        var picture = Render(new StepTimeline(View("running", "done", "running", "wait", "wait", "wait"), "/u/state") { Live = false });
        Assert.DoesNotContain("data-poll", picture);
        var done = Render(new StepTimeline(View("done", "done", "done", "done", "done", "done"), "/u/state"));
        Assert.DoesNotContain("data-poll", done); Assert.DoesNotContain("<noscript>", done); Assert.Contains("class=\"ud-result ok\"", done);
        var failed = Render(new StepTimeline(View("failed", "done", "done", "done", "done", "failed"), "/u/state"));
        Assert.Contains("class=\"ud-result fail\" role=\"alert\"", failed);
    }

    [Fact]
    public void The_poll_script_writes_class_names_and_text_only()
    {
        var js = Repo.Read("src", "Base.Ui", "Components", "StepTimeline", "StepTimeline.js");
        Assert.DoesNotMatch(@"innerHTML|outerHTML|insertAdjacent|createElement|document\.write|\.append\(|\.replaceChildren|Range\(|DOMParser|eval\(|new Function", js);
        Assert.Contains("textContent", js);
        Assert.Contains("localPath(this.dataset.poll)", js);           // a path of this origin only: the one guard of dom.js
        var dom = Repo.Read("src", "Base.Ui", "Components", "Script", "dom.js");
        Assert.Contains("u.origin === location.origin", dom);
        Assert.Contains("p.startsWith('//')", dom);
        Assert.Contains("credentials: 'same-origin'", js);
        Assert.Matches(@"customElements\.define\('b-steptimeline', ", js);
    }

    [Fact]
    public void The_texts_of_the_three_parts_exist_in_both_languages()
    {
        foreach (var lang in new[] { "en", "de" })
            foreach (var key in new[] { "steptimeline.step.backup", "steptimeline.step.download", "steptimeline.step.install", "steptimeline.step.restart", "steptimeline.step.check", "steptimeline.steps", "steptimeline.progress", "steptimeline.part",
                "updatehero.ready", "updatehero.ready_one", "updatehero.running", "updatehero.running_one", "updatehero.done", "updatehero.failed", "updatehero.progress",
                "updatenotes.open", "updatenotes.whats_new", "updatenotes.kind_new", "updatenotes.kind_better", "updatenotes.kind_fixed", "updatenotes.kind_security", "updaterow.go", "updaterow.skip", "updaterow.skip_title", "updaterow.retry", "updaterow.undo", "updaterow.undo_short", "updaterow.version", "updatefacts.security", "updatefacts.restart", "updatefacts.put_back", "updatefacts.done", "updaterow.tag_security", "updaterow.tag_restart", "updaterow.state_done", "updaterow.state_failed", "updaterow.runs", "updatelist.count", "updatelist.count_one", "updatehistory.title", "updatehistory.updated", "updatehistory.put_back" })
                Assert.True(Real[lang].Has(key), $"{lang}: {key}");
    }

    private static UpdateRow Row(UpdateRowState state = UpdateRowState.Ready, bool security = false) => new("Fin <ance>", "/updates/finance")
    {
        Id = "finance", From = "2.2.0", To = "2.3.0", SizeBytes = 72_000_000, State = state, Security = security, Restart = security, Step = 1, StepPercent = 40, Percent = 28, Now = "Download · 24 of 72 MB",
        ActionAddress = "/updates/finance/go", ActionFields = [("update", "finance")], SkipAddress = "/updates/finance/skip",
    };

    [Fact]
    public void A_ready_row_has_two_keys_no_menu_the_tags_and_its_live_area_hidden()
    {
        var html = Render(new UpdateList([new UpdateRow("Fin <ance>", "/updates/finance") { From = "2.2.0", To = "2.3.0", SizeBytes = 72_000_000, Security = true, Restart = true, ActionAddress = "/updates/finance/go", ActionFields = [("update", "finance")], SkipAddress = "/updates/finance/skip", SkipFields = [("version", "2.3<0")] }]) { Title = "Home server" });
        Assert.Contains("<a class=\"rn ur-name\" href=\"/updates/finance\">Fin &lt;ance&gt;</a>", html);
        Assert.Contains("2.2.0", html); Assert.Contains("<b>2.3.0</b>", html); Assert.Contains("72", html);
        Assert.Contains("<span class=\"ur-live\" hidden>", html);
        Assert.Contains("<span class=\"ur-one\">", html); Assert.Contains("<span class=\"ur-skip\">", html);
        Assert.DoesNotContain("btn go", html); Assert.DoesNotContain("<details", html); Assert.DoesNotContain("menu", html);     // white keys, no menu, no details key
        Assert.Equal(2, Count(html, "class=\"btn outline sm phone-round\""));
        Assert.Contains("action=\"/updates/finance/go\"", html); Assert.Contains("action=\"/updates/finance/skip\"", html);
        Assert.Contains("name=\"version\" value=\"2.3&lt;0\"", html); Assert.Contains("name=\"update\" value=\"finance\"", html);
        Assert.Contains("aria-label=\"Skip this version\" title=\"Skip this version\"", html);
        Assert.Contains("Security", html); Assert.Contains("Restart", html);
        Assert.Equal(5, Count(html, "<i></i>"));                                            // five marks, none lit
        Assert.Contains("1 update", html);
        Assert.DoesNotMatch(@"\sstyle\s*=", html);
    }

    [Fact]
    public void A_skipped_row_has_only_the_way_back_and_does_not_count()
    {
        var row = new UpdateRow("Photos", "/updates/photos") { To = "1.4.0", Undo = true, Security = true, ActionAddress = "/go", SkipAddress = "/updates/photos/skip", SkipFields = [("update", "photos")] };
        var html = Render(new UpdateList([row]) { Title = "Skipped", Symbol = "x" });
        Assert.Contains("Show it again", html); Assert.Contains("action=\"/updates/photos/skip\"", html);
        Assert.Contains("is-skip", html); Assert.Contains("Version 1.4.0", html); Assert.Contains("Security", html);
        Assert.DoesNotContain("ur-one", html); Assert.DoesNotContain("action=\"/go\"", html); Assert.DoesNotContain("ur-gn", html);
        var mixed = Render(new UpdateList([row, Row()]) { Title = "Apps" });
        Assert.Contains("1 update<", mixed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_tags_are_the_shield_in_warn_tone_and_the_power_sign_in_info_tone(bool head)
    {
        var html = Render(head ? Head() : new UpdateList([Row(security: true)]));
        var security = Between(html, "<span class=\"badge warn\"", "</span>");
        Assert.Contains("#shield", security); Assert.Contains("Security", security);
        var restart = Between(html, "<span class=\"badge info\"", "</span>");
        Assert.Contains("#power", restart); Assert.Contains("Restart", restart);
    }

    [Fact]
    public void A_running_row_shows_the_live_area_and_no_button_and_the_marks_follow_the_step()
    {
        var html = Render(new UpdateList([Row(UpdateRowState.Running)]));
        Assert.DoesNotContain("<span class=\"ur-live\" hidden>", html);
        Assert.Contains("<span class=\"rm ur-sub\" hidden>", html);
        Assert.Contains("ur-one", html); Assert.Contains("is-run", html);       // the key is written, hidden by the style, so its room stays
        Assert.Contains("<i class=\"ok\"></i><i class=\"run ur-sp-40\"></i><i></i><i></i><i></i>", html);
        Assert.Contains("Download · 24 of 72 MB", html); Assert.Contains("28 %", html);
        Assert.DoesNotContain("<span class=\"ur-pct\" hidden>", html);
        Assert.Contains("is-run", html);
    }

    [Fact]
    public void A_done_and_a_failed_row_say_so_with_a_badge()
    {
        var done = Render(new UpdateList([Row(UpdateRowState.Done)]));
        Assert.Contains("up to date", done); Assert.Contains("2.3.0 runs · just now", done); Assert.Contains("is-ok", done);
        var mixed = Render(new UpdateList([Row(UpdateRowState.Done), Row(), Row()]) { Title = "Apps" });       // the head counts what still waits, not what is up to date
        Assert.Contains("2 updates", mixed); Assert.DoesNotContain("3 updates", mixed);
        var failed = Render(new UpdateList([Row(UpdateRowState.Failed)]));
        Assert.Contains("put back", failed); Assert.Contains("<i class=\"ok\"></i><i class=\"fail\"></i><i></i><i></i><i></i>", failed);
        Assert.Contains("is-fail", failed);
    }

    [Fact]
    public void A_current_list_is_the_head_alone_with_the_ok_tag()
    {
        var html = Render(new UpdateList([]) { Title = "Lap <top>", Subtitle = "Windows 11", Current = true }, "de");
        Assert.Contains("ur-group ur-current", html); Assert.Contains("Lap &lt;top&gt;", html);
        Assert.Contains("<span class=\"badge ok\">", html); Assert.Contains("aktuell", html);
        Assert.DoesNotContain("<ul", html); Assert.DoesNotContain("ur-gn", html);
    }

    [Fact]
    public void The_history_encodes_every_word_and_tags_the_result()
    {
        var html = Render(new UpdateHistory([
            new UpdatePast("Cal <endar>", "1.4<0", "yesterday & 03:12", false) { ImageHref = "/img/calendar.svg" },
            new UpdatePast("Mail", null, "20.12.", true),
        ]), "de");
        Assert.Contains("Zuletzt", html);
        Assert.Contains("Cal &lt;endar&gt; <span class=\"ur-v\">1.4&lt;0</span>", html);
        Assert.Contains("yesterday &amp; 03:12", html);
        Assert.Contains("src=\"/img/calendar.svg\"", html); Assert.Contains("ur-pic sym", html);
        var ok = Between(html, "<span class=\"badge ok\">", "</span>"); Assert.Contains("aktualisiert", ok); Assert.Contains("#check-circle", ok);
        var back = Between(html, "<span class=\"badge warn\">", "</span>"); Assert.Contains("zurückgesetzt", back); Assert.Contains("#refund", back);
        Assert.Equal(1, Count(html, "class=\"ur-v\""));
        Assert.Equal("", Render(new UpdateHistory([])));
        Assert.Throws<ArgumentException>(() => new UpdatePast("x", null, "now", false) { ImageHref = "https://example.com/a.svg" });
    }

    [Fact]
    public void A_back_link_is_for_every_width_unless_it_says_wide_only()
    {
        Assert.Contains("<a class=\"back-link\" href=\"/updates\">", Render(new BackLink("/updates", "updatehistory.title")));
        Assert.Contains("<a class=\"back-link wide-only\" href=\"/updates\">", Render(new BackLink("/updates", "updatehistory.title") { WideOnly = true }));
        Assert.Contains(".back-link.wide-only { display: none; }", Repo.KitCss());
    }

    [Fact]
    public void The_note_is_a_shield_and_an_encoded_sentence()
    {
        var html = Render(new UpdateNote("Saved <first> & then"));
        Assert.StartsWith("<p class=\"muted ur-foot\">", html);
        Assert.Contains("#shield", html); Assert.Contains("<span>Saved &lt;first&gt; &amp; then</span>", html);
    }

    [Fact]
    public void A_row_takes_only_paths_of_this_server()
    {
        Assert.Throws<ArgumentException>(() => new UpdateRow("x", "https://example.com/x"));
        Assert.Throws<ArgumentException>(() => new UpdateRow("x", "/x") { ImageHref = "https://example.com/a.svg" });
        Assert.Throws<ArgumentException>(() => new UpdateRow("x", "/x") { ActionAddress = "//example.com/go" });
        Assert.Throws<ArgumentException>(() => new UpdateRow("x", "/x") { SkipAddress = "https://example.com/skip" });
        Assert.Throws<ArgumentException>(() => new UpdateHero(UpdateHeroState.Ready, 1) { ImageHref = "https://example.com/a.svg" });
        Assert.Contains("src=\"/img/hosts.svg\"", Render(new UpdateRow("x", "/x") { ImageHref = "/img/hosts.svg" }.AsList()));
        Assert.Contains("ur-pic sym", Render(new UpdateRow("x", "/x").AsList()));
    }

    [Fact]
    public void The_hero_shows_its_meter_only_while_something_runs_and_keeps_its_parts_in_every_state()
    {
        var ready = Render(new UpdateHero(UpdateHeroState.Ready, 8) { Why = "3 with a security fix" });
        Assert.Contains("8 updates ready", ready); Assert.Contains("<span class=\"ur-hero-n\" aria-hidden=\"true\">8</span>", ready); Assert.Contains("<div class=\"ur-hero-meter\" hidden>", ready);
        Assert.Equal("1 update ready", Between(Render(new UpdateHero(UpdateHeroState.Ready, 1)), "role=\"status\">", "</div>"));
        var running = Render(new UpdateHero(UpdateHeroState.Running, 3) { Percent = 42, Now = "Finance: Download" });
        Assert.DoesNotContain("ur-hero-meter\" hidden", running); Assert.Contains("42 %", running); Assert.Contains("Updates running", running); Assert.Contains("role=\"meter\"", running);
        var done = Render(new UpdateHero(UpdateHeroState.Done, 0));
        Assert.Contains("ur-hero done", done); Assert.Contains("Everything is up to date", done); Assert.Contains("ur-hero-why", done);
        Assert.Contains("Done · 2 put back", Render(new UpdateHero(UpdateHeroState.Failed, 2)));
        Assert.Contains("Alles aktuell", Render(new UpdateHero(UpdateHeroState.Done, 0), "de"));
    }

    [Fact]
    public void The_facts_are_tags_for_what_is_there_and_one_green_tag_when_done()
    {
        var html = Render(new UpdateFacts { Security = 3, Restart = 1, Checked = "Looked <today>" }, "de");
        Assert.Contains("badge lg warn", html); Assert.Contains("3 Sicherheit", html); Assert.Contains("1 Neustart", html); Assert.Contains("Looked &lt;today&gt;", html);
        Assert.DoesNotContain("zurückgesetzt", html); Assert.DoesNotContain("badge lg ok", html);
        var done = Render(new UpdateFacts { Done = true }, "de"); Assert.Contains("badge lg ok", done); Assert.Contains("Alles aktuell", done);
        Assert.Contains("1 zurückgesetzt", Render(new UpdateFacts { PutBack = 1 }, "de"));
        Assert.Equal("", Render(new UpdateFacts()));
        Assert.DoesNotContain("ur-tagrow", Render(new UpdateFacts { Checked = "now" }));      // no tag, no empty strip
        Assert.Contains("<div class=\"ur-tagrow swipe keep\"><b-swipe></b-swipe></div>", Render(new UpdateFacts { Checked = "now", KeepRoom = true }));      // unless the app keeps its room
    }

    [Fact]
    public void Notes_are_a_card_or_a_popover_behind_a_key_and_every_word_is_encoded()
    {
        var lines = new List<UpdateNoteLine> { new(UpdateNoteKind.New, "Re<ceipts>", "a & b"), new(UpdateNoteKind.Security, "Sign-in", null), new(UpdateNoteKind.Plain, "just <a line>", null) };
        lines.AddRange(Enumerable.Range(0, 20).Select(i => new UpdateNoteLine(UpdateNoteKind.Fixed, new string('x', 400), "tail")));
        var card = Render(new UpdateNotes("New in <2.3.0>", lines) { Date = "21 Dec" }, "de");
        Assert.Contains("id=\"notes\"", card); Assert.Contains("New in &lt;2.3.0&gt;", card);
        Assert.Contains("<b>Re&lt;ceipts&gt;</b><span>a &amp; b</span>", card); Assert.Contains("just &lt;a line&gt;", card);
        Assert.Contains("#plus", card); Assert.Contains("#bug", card); Assert.Contains("#shield", card); Assert.Contains("Neu<", card); Assert.Contains("Behoben<", card);
        Assert.Equal(12, Count(card, "<li class=\"nt-"));
        Assert.DoesNotContain(new string('x', 301), card);
        var row = Render(new UpdateList([new UpdateRow("Finance", "/updates/finance") { Notes = new UpdateNotes("Finance 2.3.0", lines) }]));
        Assert.Contains("popovertarget=\"nt-updates-finance\"", row); Assert.Contains("id=\"nt-updates-finance\" popover=\"\"", row);
        Assert.Contains("popovertargetaction=\"hide\"", row); Assert.Contains("href=\"/updates/finance#notes\"", row);
        Assert.DoesNotContain("id=\"notes\"", row);
        Assert.Equal("", Render(new UpdateNotes("x", [])));
        Assert.DoesNotContain("nt-key", Render(new UpdateRow("x", "/x") { Notes = new UpdateNotes("x", []) }.AsList()));
    }

    [Fact]
    public void A_menu_count_has_a_tone_only_when_an_app_asks_for_one()
    {
        static string Write(MenuBadge b) { var buffer = new ArrayBufferWriter<byte>(); var h = new Html(buffer, Real["en"], "tok", null, null); b.Write(ref h); return Encoding.UTF8.GetString(buffer.WrittenSpan); }
        Assert.StartsWith("<span class=\"nav-badge count\">", Write(MenuBadge.Of(8)));
        Assert.StartsWith("<span class=\"nav-badge count nv-accent\">", Write(MenuBadge.Of(8, MenuBadgeTone.Accent)));
        Assert.StartsWith("<span class=\"nav-badge count nv-amber\">", Write(MenuBadge.Of(8, MenuBadgeTone.Amber)));
        Assert.True(MenuBadge.Of(0, MenuBadgeTone.Amber).IsNone);
    }

    [Fact]
    public void A_row_can_have_a_key_of_its_own_that_asks_or_posts()
    {
        var ask = Render(new UpdateRow("Restart needed", "/r") { From = "New kernel", Key = new("common.save", "power", "/r") }.AsList(), "de");
        Assert.Equal(2, Count(ask, "data-dialog")); Assert.Contains("href=\"/r\"", ask); Assert.Contains("#power", ask); Assert.Contains("ur-one", ask);
        Assert.DoesNotContain("Aktualisieren", ask); Assert.DoesNotContain("phone-round", ask); Assert.DoesNotContain("<form", ask);
        var fix = Render(new UpdateRow("Caddy does not start", "/r") { From = "Apps are away", State = UpdateRowState.Failed, Key = new("common.save", "check"), ActionAddress = "/fix", ActionFields = [("fix", "1")] }.AsList(), "de");
        Assert.Contains("is-fail is-own", fix); Assert.Contains("action=\"/fix\"", fix); Assert.Contains("name=\"fix\"", fix);
        Assert.Contains("<span class=\"ur-live\" hidden>", fix); Assert.Contains("Apps are away", fix); Assert.DoesNotContain("class=\"badge", fix);
        // it is no update: the head of the list counts the others
        var list = Render(new UpdateList([new UpdateRow("Restart needed", "/r") { Key = new("common.save", "power", "/r") }, new UpdateRow("Finance", "/f") { To = "2" }]) { Title = "Home server" });
        Assert.Contains("1 update<", list);
        // without an address of either kind there is no key
        Assert.DoesNotContain("ur-one", Render(new UpdateRow("x", "/r") { State = UpdateRowState.Failed, Key = new("common.save", "check") }.AsList()));
        Assert.Throws<ArgumentException>(() => Render(new UpdateRow("x", "/r") { Key = new("common.save", "power", "https://example.com/") }.AsList()));
        var done = Render(new UpdateRow("Home server is back", "/r") { State = UpdateRowState.Done, Note = "All apps run", NoBadge = true }.AsList());
        Assert.Contains("is-ok", done); Assert.Contains("All apps run", done); Assert.DoesNotContain("class=\"badge", done);
    }

    [Fact]
    public void A_put_back_row_says_so_and_can_be_tried_again()
    {
        UpdateRow Failed(bool putBack, string? action = "/go") => new("x", "/x") { State = UpdateRowState.Failed, Step = 4, Now = "no", PutBack = putBack, ActionAddress = action, SkipAddress = "/skip" };
        var retry = Render(Failed(true).AsList(), "de");
        Assert.Contains("is-retry", retry); Assert.Contains("aria-label=\"Noch einmal versuchen\" title=\"Noch einmal versuchen\"", retry);
        var badge = Between(retry, "<span class=\"badge warn\" title=\"zurückgesetzt\">", "</span>"); Assert.Contains("#refund", badge);
        Assert.Equal(1, Count(retry, "</svg>zurückgesetzt"));
        var told = Render(Failed(true, null).AsList());
        Assert.DoesNotContain("is-retry", told); Assert.DoesNotContain("ur-one", told); Assert.Contains("#refund", told);
        var other = Render(Failed(false).AsList());
        Assert.DoesNotContain("is-retry", other); Assert.DoesNotContain("Try again", other); Assert.DoesNotContain("#refund", other); Assert.Contains("badge gone", other);
    }

    private static UpdateRow Mine(UpdateRowState state, bool putBack = false) => new("x", "/x")
    {
        Id = "x", State = state, PutBack = putBack, From = "1", To = "2", Step = 1, StepPercent = 40, Percent = 28, Now = "Download", SkipAddress = "/skip", Do = new LinkButton("/mine", "common.save", ButtonKind.Outline),
    };

    [Theory]
    [InlineData(UpdateRowState.Ready, false)]
    [InlineData(UpdateRowState.Running, false)]
    [InlineData(UpdateRowState.Done, false)]
    [InlineData(UpdateRowState.Failed, false)]
    [InlineData(UpdateRowState.Failed, true)]
    public void A_part_of_the_caller_stands_in_the_first_place_in_every_state_with_nothing_beside_it(UpdateRowState state, bool putBack)
    {
        var html = Render(Mine(state, putBack).AsList());
        Assert.Contains("has-do", html);
        Assert.Contains("<span class=\"ur-slot\"><span class=\"ur-do\"><a ", html);
        Assert.Contains("href=\"/mine\"", html);
        Assert.DoesNotContain("ur-one", html); Assert.DoesNotContain("ur-pct", html); Assert.DoesNotContain("ur-state", html);
        Assert.DoesNotContain("class=\"badge", html); Assert.DoesNotContain("28 %", html); Assert.DoesNotContain("is-retry", html);
        Assert.Contains("<span class=\"ur-skip\">", html); Assert.Contains("action=\"/skip\"", html);       // the second place is as it was
        Assert.Equal(5, Count(html, "<i>") + Count(html, "<i class="));
        if (state is UpdateRowState.Running or UpdateRowState.Failed) Assert.Contains("<span class=\"ur-now\">Download</span>", html);
    }

    [Fact]
    public void A_row_without_a_part_of_its_own_is_as_before_and_a_skipped_one_ignores_it()
    {
        var plain = Render(Row().AsList());
        Assert.DoesNotContain("has-do", plain); Assert.DoesNotContain("ur-do", plain);
        Assert.Contains("<span class=\"row-end\"><span class=\"ur-slot\"><span class=\"ur-one\">", plain);
        Assert.Contains("<span class=\"ur-pct\" hidden>28 %</span><span class=\"ur-state\"></span></span><span class=\"ur-skip\">", plain);
        UpdateRow Skipped(IComponent? mine) => new("x", "/x") { Undo = true, To = "2", SkipAddress = "/s", ActionAddress = "/go", Do = mine };
        Assert.Equal(Render(Skipped(null).AsList()), Render(Skipped(new LinkButton("/mine", "common.save", ButtonKind.Outline)).AsList()));
    }

    [Fact]
    public void A_part_of_its_own_refuses_a_key_a_link_or_an_action_of_the_row()
    {
        var mine = new LinkButton("/mine", "common.save", ButtonKind.Outline);
        Assert.Throws<ArgumentException>(() => Render(new UpdateRow("x", "/x") { Do = mine, ActionAddress = "/go" }.AsList()));
        Assert.Throws<ArgumentException>(() => Render(new UpdateRow("x", "/x") { Do = mine, Open = new LinkButton("/o", "common.save", ButtonKind.Outline) }.AsList()));
    }

    [Fact]
    public void A_part_of_its_own_stands_in_the_place_of_a_rows_own_key_and_the_row_stays_no_update()
    {
        var row = new UpdateRow("x", "/x") { State = UpdateRowState.Failed, From = "gone", Key = new("common.save", "check"), Do = new LinkButton("/mine", "common.save", ButtonKind.Outline) };
        var list = Render(new UpdateList([row]) { Title = "Home" });
        Assert.Contains("is-fail is-own has-do", list);
        Assert.Contains("<span class=\"ur-slot\"><span class=\"ur-do\"><a ", list);
        Assert.Contains("<span class=\"rm ur-sub\">gone</span>", list);       // the second line stands: no step marks in its place
        Assert.DoesNotContain("ur-one", list); Assert.Contains("up to date", list);
    }

    [Fact]
    public void A_key_in_the_place_of_a_rows_own_key_keeps_its_words_on_a_narrow_list()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "UpdateRow", "UpdateRow.css");
        Assert.Contains(".ur-row.has-do:not(.is-own) .ur-slot { width: var(--touch); }", css);
        Assert.Contains(".ur-row.has-do.is-own .ur-slot { width: 10.25rem; }", css);      // narrower than on a wide list: the name keeps its room
        var keys = Repo.Read("src", "Base.Ui", "Components", "Button", "JobKeys.css");
        Assert.Contains(".ur-row.has-do.is-own .jk .btn:is(.jk-key, .jk-link) { font-size: var(--text-s); padding-inline: 6px; }", keys);
        Assert.DoesNotContain(".ur-row.has-do .ur-slot { width: var(--touch); }", css);
        Assert.Contains(".ur-row.has-do .ur-slot { width: 10.5rem;", css);       // the one width for the words, in every state
    }

    [Fact]
    public void A_list_with_parts_to_swap_wraps_its_rows_and_one_without_is_as_before()
    {
        var mine = new JobKey("/go", "common.save") { PhoneRound = true };
        UpdateRow[] rows = [new UpdateRow("x", "/x") { SkipAddress = "/skip", Do = mine }];
        var plain = Render(new UpdateList(rows) { Title = "Apps" });
        Assert.DoesNotContain("b-swap", plain);
        var swapping = Render(new UpdateList(rows) { Title = "Apps", SwapParts = ["head", "board"] });
        Assert.Contains("<b-swap data-parts=\"head board\"><ul class=\"list ur-list\">", swapping);
        Assert.Contains("</ul></b-swap></section>", swapping);
        Assert.Equal(plain, swapping.Replace("<b-swap data-parts=\"head board\">", "").Replace("</b-swap>", ""));
        // the key inside posts its own form: it takes the submit before the b-swap around it sees it, and the script of b-swap leaves a taken one alone
        Assert.Contains("<b-jobkey", swapping);
        Assert.Contains("event.defaultPrevented", Repo.Read("src", "Base.Ui", "Components", "Swap", "Swap.js"));
        Assert.Contains("this.addEventListener('submit', this.#press)", Repo.Read("src", "Base.Ui", "Components", "JobKey", "JobKey.js"));
        Assert.DoesNotContain("b-swap", Render(new UpdateList([]) { Title = "Laptop", Current = true, SwapParts = ["board"] }));
        Assert.Throws<ArgumentException>(() => Render(new UpdateList(rows) { SwapParts = ["Not a name"] }));
    }

    [Fact]
    public void Rows_with_a_part_of_their_own_are_counted_as_the_others()
    {
        var list = Render(new UpdateList([Mine(UpdateRowState.Ready), Mine(UpdateRowState.Running), Mine(UpdateRowState.Failed, true), Mine(UpdateRowState.Done)]) { Title = "Apps" });
        Assert.Contains("3 updates", list);
    }

    [Fact]
    public void A_narrow_list_has_its_short_words_and_a_place_has_a_tag_slot()
    {
        var row = new UpdateRow("x", "/x") { State = UpdateRowState.Running, Now = "Downloading 40 of <72> MB", NowShort = "Down<load>", From = "1", To = "2" };
        var html = Render(row.AsList());
        Assert.Contains("<span class=\"ur-long\">Downloading 40 of &lt;72&gt; MB</span><span class=\"ur-brief\">Down&lt;load&gt;</span>", html);
        Assert.Equal(2, Count(html, "class=\"ur-brief\""));
        Assert.DoesNotContain("ur-brief", Render(new UpdateRow("x", "/x") { Now = "n" }.AsList()));
        var undo = Render(new UpdateRow("x", "/x") { Undo = true, SkipAddress = "/s" }.AsList());
        Assert.Contains("<span class=\"ur-full\">Show it again</span><span class=\"ur-cut\">Show</span>", undo); Assert.Contains("aria-label=\"Show it again\"", undo); Assert.DoesNotContain("phone-round", undo);
        var tag = Badge.OfText("Restart <needed>", BadgeKind.Info);
        var waiting = Render(new UpdateList([row]) { Title = "Home", Tag = tag });
        Assert.Contains("class=\"ur-gtag\"", waiting); Assert.Contains("Restart &lt;needed&gt;", waiting); Assert.Contains("class=\"ur-gn\"", waiting);
        var current = Render(new UpdateList([]) { Title = "Laptop", Current = true, Tag = Badge.OfText("Not answering", BadgeKind.No) });
        Assert.Contains("Not answering", current); Assert.DoesNotContain("up to date", current);
    }

    private static UpdateHead Head(int? percent = null, string state = "", string? text = "ready") => new("Fin <ance>", "2.3.0") { From = "2.2.0", Where = "Home & server", Security = true, Restart = true, Percent = percent, RingState = state, RingText = text };

    [Fact]
    public void The_head_writes_the_name_the_versions_the_tags_and_encodes_the_words()
    {
        var html = Render(Head());
        Assert.Contains("<div class=\"ud-name\">Fin &lt;ance&gt;</div>", html);
        Assert.Contains("2.2.0", html); Assert.Contains("<b>2.3.0</b>", html); Assert.Contains("Home &amp; server", html);
        Assert.Contains("Security", html); Assert.Contains("Restart", html);
        Assert.DoesNotContain("<h1", html);
        Assert.DoesNotMatch(@"\sstyle\s*=", html);
        Assert.Contains("<span class=\"ud-sym\" aria-hidden=\"true\">", html);
        Assert.Contains("src=\"/img/finance.svg\"", Render(new UpdateHead("x", "1") { ImageHref = "/img/finance.svg" }));
        Assert.Throws<ArgumentException>(() => new UpdateHead("x", "1") { ImageHref = "https://example.com/a.svg" });
        Assert.Throws<ArgumentException>(() => Render(new UpdateHead("x", "1") { RingState = "warn" }));
    }

    [Fact]
    public void The_head_keeps_the_same_elements_and_classes_in_every_state_but_the_ring_share_and_colour()
    {
        var waiting = Render(Head());
        var running = Render(Head(7, "", "step 2/5"));
        var done = Render(Head(100, "ok", "done"));
        var failed = Render(Head(64, "danger", null));
        Assert.Contains("class=\"ud-ring dial-p-0\"", waiting); Assert.Contains("<b class=\"ud-pct\">\u2013</b>", waiting);
        Assert.Contains("class=\"ud-ring dial-p-7\"", running); Assert.Contains("7 %", running); Assert.Contains("step 2/5", running);
        Assert.Contains("class=\"ud-ring ok dial-p-100\"", done);
        Assert.Contains("class=\"ud-ring danger dial-p-64\"", failed); Assert.Contains("<span class=\"ud-eta muted\"></span>", failed);
        static string Shape(string html) => System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(html, ">[^<]*<", "><"), "ud-ring[^\"]*dial-p-[0-9]+", "ud-ring");
        Assert.Equal(Shape(waiting), Shape(running)); Assert.Equal(Shape(waiting), Shape(done)); Assert.Equal(Shape(waiting), Shape(failed));
    }

    [Fact]
    public async Task An_app_that_asks_for_them_serves_the_pictures_of_the_embedded_sets_only()
    {
        var token = TestContext.Current.CancellationToken;
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { AppPictures = true });
        foreach (var id in new[] { "finance", "hosts" })
        {
            var r = await kit.Client.GetAsync(AppPictures.Href(id), token);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal("image/svg+xml", r.Content.Headers.ContentType!.MediaType);
            Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("no-cache", r.Headers.CacheControl!.ToString());
            Assert.NotNull(r.Headers.ETag);
            using var own = typeof(AppPictures).Assembly.GetManifestResourceStream($"appicons/{id}/icon.svg")!;
            using var copy = new MemoryStream();
            await own.CopyToAsync(copy, token);
            Assert.Equal(copy.ToArray(), await r.Content.ReadAsByteArrayAsync(token));
        }
        foreach (var path in new[] { "/base/app-pictures/nope.svg", "/base/app-pictures/mail.svg", "/base/app-pictures/..%2Ffinance%2Ficon.svg", "/base/app-pictures/..%5Cfinance.svg", "/base/app-pictures/finance" })
            Assert.Equal(HttpStatusCode.NotFound, (await kit.Client.GetAsync(path, token)).StatusCode);
    }

    [Fact]
    public async Task The_app_pictures_are_off_by_default()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        Assert.Equal(HttpStatusCode.NotFound, (await kit.Client.GetAsync("/base/app-pictures/finance.svg", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public void The_address_of_a_picture_is_a_path_of_this_server_and_null_for_an_unknown_id()
    {
        Assert.Equal("/base/app-pictures/finance.svg", AppPictures.Href("finance"));
        Assert.True(Base.Service.RequestChecks.IsOwnImagePath(AppPictures.Href("hosts")));
        foreach (var id in new[] { "nope", "", "../finance", "finance/../paper", "Finance" }) Assert.Null(AppPictures.Href(id));
    }

    private static UpdateRow Marked(params (string, string, string)[] marks) => new("Finance", "/u/a") { From = "1.0", To = "2.0", Security = true, Restart = true, Marks = marks, ActionAddress = "/u" };

    [Fact]
    public void Marks_stand_after_security_and_restart_in_the_order_given()
    {
        var html = Render(Marked(("updaterow.go", "database", "info"), ("updaterow.skip", "arrow-up", "gone")));
        var security = html.IndexOf("class=\"badge warn\"", StringComparison.Ordinal);
        var restart = html.IndexOf("class=\"badge info\"", StringComparison.Ordinal);
        var first = html.IndexOf("class=\"badge info\"", restart + 1, StringComparison.Ordinal);
        var second = html.IndexOf("class=\"badge gone\"", StringComparison.Ordinal);
        Assert.True(security >= 0 && security < restart && restart < first && first < second, html);
        Assert.Contains("#database", html);
        Assert.Contains("has-marks", html);
    }

    [Fact]
    public void A_row_takes_at_most_two_marks_of_a_known_tone()
    {
        var mark = ("updaterow.go", "database", "warn");
        Assert.Throws<ArgumentException>(() => Marked(mark, mark, mark));
        foreach (var tone in new[] { "ok", "danger", "Info", "", null! }) Assert.Throws<ArgumentException>(() => Marked(("updaterow.go", "database", tone)));
    }

    [Theory]
    [InlineData(UpdateRowState.Ready)]
    [InlineData(UpdateRowState.Failed)]
    [InlineData(UpdateRowState.Done)]
    [InlineData(UpdateRowState.Running)]
    public void The_second_line_wraps_only_when_asked_and_not_while_the_row_runs(UpdateRowState state)
    {
        UpdateRow Row(bool wrap) => new("Finance", "/u/a") { State = state, From = "1.0", Now = "A long reason", NowShort = "Short", WrapNote = wrap };
        var plain = Render(Row(false));
        Assert.DoesNotContain("is-wrap", plain);
        Assert.Contains("ur-brief", plain);
        var wrapped = Render(Row(true));
        if (state == UpdateRowState.Running) Assert.Equal(plain, wrapped);
        else
        {
            Assert.Contains("is-wrap", wrapped);
            Assert.DoesNotContain("ur-brief", wrapped);      // the whole words win over the short ones
            Assert.DoesNotContain("has-short", wrapped);
        }
    }

    [Fact]
    public void A_row_without_marks_and_wrapping_is_byte_for_byte_as_before_them()
    {
        (string, string)[] f = [("update", "a")];
        UpdateRow[] rows = [
            new("Finance", "/u/a") { Id = "a", From = "2.2.0", To = "2.3.0", SizeBytes = 72_000_000, Security = true, Restart = true, ActionAddress = "/u", ActionFields = f, SkipAddress = "/u", SkipFields = f },
            new("Mail", "/u/b") { From = "1.2.0", To = "1.2.1", State = UpdateRowState.Failed, Step = 4, Now = "Check not green", NowShort = "Put back", PutBack = true, ActionAddress = "/u", SkipAddress = "/u" },
            new("Restart needed", "/u/c") { Symbol = "power", From = "New kernel", Key = new("updaterow.go", "power"), ActionAddress = "/u" }];
        // written by the code of the commit before the marks
        string[] before = [
            """
            <li class="ur-row" data-id="a" data-state="ready"><div class="row"><span class="ur-pic sym" aria-hidden="true"><svg class="icon" aria-hidden="true"><use href="/a/test/icons-16.svg#refresh"></use></svg></span><div class="g"><span class="ur-nl"><a class="rn ur-name" href="/u/a">Finance</a></span><span class="rm ur-sub">2.2.0 <span class="ur-arrow" aria-hidden="true">→</span> <b>2.3.0</b> · 72 MB</span><span class="ur-live" hidden><span class="ur-strip" aria-hidden="true"><i></i><i></i><i></i><i></i><i></i></span><span class="ur-now"></span></span></div><span class="ur-tags"> <span class="badge warn" title="Security"><svg class="icon" aria-hidden="true"><use href="/a/test/icons-16.svg#shield"></use></svg>Security</span>  <span class="badge info" title="Restart"><svg class="icon" aria-hidden="true"><use href="/a/test/icons-16.svg#power"></use></svg>Restart</span> </span><span class="row-end"><span class="ur-slot"><span class="ur-one"><form method="post" action="/u"><input type="hidden" name="_token" value="tok"><input type="hidden" name="update" value="a"><button class="btn outline sm phone-round" aria-label="Update" title="Update" type="submit"><svg class="icon" aria-hidden="true"><use href="/a/test/icons-16.svg#refresh"></use></svg>Update</button></form></span><span class="ur-pct" hidden>0 %</span><span class="ur-state"></span></span><span class="ur-skip"><form method="post" action="/u"><input type="hidden" name="_token" value="tok"><input type="hidden" name="update" value="a"><button class="btn outline sm phone-round" aria-label="Skip this version" title="Skip this version" type="submit"><svg class="icon" aria-hidden="true"><use href="/a/test/icons-16.svg#x"></use></svg>Skip</button></form></span></span></div></li>
            """,
            """
            <li class="ur-row is-fail is-retry has-short" data-state="failed"><div class="row"><span class="ur-pic sym" aria-hidden="true"><svg class="icon" aria-hidden="true"><use href="/a/test/icons-16.svg#refresh"></use></svg></span><div class="g"><span class="ur-nl"><a class="rn ur-name" href="/u/b">Mail</a></span><span class="rm ur-sub" hidden><span class="ur-long">1.2.0 <span class="ur-arrow" aria-hidden="true">→</span> <b>1.2.1</b></span><span class="ur-brief">Put back</span></span><span class="ur-live"><span class="ur-strip" aria-hidden="true"><i class="ok"></i><i class="ok"></i><i class="ok"></i><i class="ok"></i><i class="fail"></i></span><span class="ur-now"><span class="ur-long">Check not green</span><span class="ur-brief">Put back</span></span></span></div><span class="ur-tags"> <span class="badge warn" title="put back"><svg class="icon" aria-hidden="true"><use href="/a/test/icons-16.svg#refund"></use></svg>put back</span> </span><span class="row-end"><span class="ur-slot"><span class="ur-one"><form method="post" action="/u"><input type="hidden" name="_token" value="tok"><button class="btn outline sm phone-round" aria-label="Try again" title="Try again" type="submit"><svg class="icon" aria-hidden="true"><use href="/a/test/icons-16.svg#refresh"></use></svg>Try again</button></form></span><span class="ur-pct" hidden>0 %</span><span class="ur-state"></span></span><span class="ur-skip"><form method="post" action="/u"><input type="hidden" name="_token" value="tok"><button class="btn outline sm phone-round" aria-label="Skip this version" title="Skip this version" type="submit"><svg class="icon" aria-hidden="true"><use href="/a/test/icons-16.svg#x"></use></svg>Skip</button></form></span></span></div></li>
            """,
            """
            <li class="ur-row is-own" data-state="ready"><div class="row"><span class="ur-pic sym" aria-hidden="true"><svg class="icon" aria-hidden="true"><use href="/a/test/icons-16.svg#power"></use></svg></span><div class="g"><span class="ur-nl"><a class="rn ur-name" href="/u/c">Restart needed</a></span><span class="rm ur-sub">New kernel</span><span class="ur-live" hidden><span class="ur-strip" aria-hidden="true"><i></i><i></i><i></i><i></i><i></i></span><span class="ur-now"></span></span></div><span class="ur-tags"></span><span class="row-end"><span class="ur-slot"><span class="ur-one"><form method="post" action="/u"><input type="hidden" name="_token" value="tok"><button class="btn outline" type="submit"><svg class="icon" aria-hidden="true"><use href="/a/test/icons-16.svg#power"></use></svg>Update</button></form></span><span class="ur-pct" hidden>0 %</span><span class="ur-state"></span></span></span></div></li>
            """];
        Assert.Equal(before, rows.Select(r => Render(r)));
    }

    [Fact]
    public void The_catalogue_has_the_parts()
    {
        var ids = File.ReadAllLines(Repo.Path_("src", "Base.Web", "Catalogue", "catalogue-ids.txt"));
        Assert.Contains("update-head", ids); Assert.Contains("update-hero", ids); Assert.Contains("update-list", ids); Assert.Contains("update-history", ids); Assert.Contains("update-note", ids); Assert.Contains("step-timeline", ids);
    }

    private static int Count(string text, string part) { var n = 0; for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal)) n++; return n; }
    private static string Between(string text, string a, string b) { var i = text.IndexOf(a, StringComparison.Ordinal) + a.Length; return text[i..text.IndexOf(b, i, StringComparison.Ordinal)]; }
}

internal static class UpdateRowTestExtensions
{
    public static UpdateList AsList(this UpdateRow row) => new([row]);
}
