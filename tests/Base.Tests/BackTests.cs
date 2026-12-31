using System.Net;
using Base.Core;
using Base.Ui;

namespace Base.Tests;

/// <summary>
/// Back means back (decision 1061): a post that finished something leads to the place the person came from (<c>_back</c>, Return.js) when the page's own target is above, a page of one thing or a place of the app; a place that is
/// gone leads on to the next one; anything that is no page a person looks at is dropped; and without <c>_back</c> every answer is what it was.
/// </summary>
public class BackTests
{
    [Page("/probe-back", "items.read")]
    public sealed class ListPage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override ValueTask<PageResult> Post(PageContext c, FormData form) => ValueTask.FromResult(Answer(c, form));
        public override void Define(PageBody page) => page.Title("common.back").Add(new Text("list"));
    }

    [Page("/probe-back/{id:int}", "items.read")]
    public sealed class ThingPage : Page
    {
        public override ValueTask Load(PageContext c)
        {
            if (c.Route("id") == "0") c.Fail(Error.NotFound());
            return ValueTask.CompletedTask;
        }
        public override void Define(PageBody page) => page.Title("common.back").Back("/probe-back").Add(new DialogCard("common.back", "/probe-back", [], [], [], 's') { Over = false });
    }

    [Page("/probe-back/{id:int}/edit", "items.read")]
    public sealed class EditPage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override ValueTask<PageResult> Post(PageContext c, FormData form) => ValueTask.FromResult(Answer(c, form));
        public override void Define(PageBody page) => page.Title("common.back").Add(new DialogCard("common.back", "/probe-back", [], [], [], 's') { Over = true });
    }

    [Page("/probe-calendar", "items.read")]
    public sealed class CalendarPage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.Title("common.back").WithoutHead().Add(new CalendarBar("/t", "/p", "/n", "long", "short", null, "common.back", MenuItem.Link("common.back", "/d")));
    }

    [Page("/probe-next", "items.read")]
    public sealed class NextPage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.Title("common.back");
    }

    [Page("/probe-open", PageAttribute.Public)]
    public sealed class OpenPage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override ValueTask<PageResult> Post(PageContext c, FormData form) => ValueTask.FromResult(Answer(c, form));
        public override void Define(PageBody page) => page.Title("common.back");
    }

    [Page("/probe-only", "items.read", PostOnly = true)]
    public sealed class OnlyPage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override ValueTask<PageResult> Post(PageContext c, FormData form) => ValueTask.FromResult(Answer(c, form));
        public override void Define(PageBody page) { }
    }

    [Page("/probe-bounce", "items.read", BounceCrossSite = true)]
    public sealed class BouncePage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.Title("common.back");
    }

    // "to" is the page's own target; "kind": plain (no notice), onward. The page answers 418 when it can read the field of the pipeline
    private static PageResult Answer(PageContext c, FormData form)
    {
        if (form.Get("_back").Length > 0 && form.Get("_notice").Length == 0) return PageResult.Fail(Error.Invalid("invalid", "The page saw _back."));
        var to = form.Get("to");
        return form.Get("kind") switch
        {
            "plain" => PageResult.Redirect(to),
            "onward" => PageResult.Onward(to, "hint.saved"),
            _ => PageResult.Redirect(to, "hint.saved"),
        };
    }

    private const string Return = "startapp_return", Hint = "startapp_hint";

    private sealed record Run(StartAppKit Kit, TestPerson Ann) : IAsyncDisposable
    {
        public async Task<HttpResponseMessage> Post(string url, string to, string? back, string kind = "")
        {
            var fields = new List<KeyValuePair<string, string>> { new("to", to), new("kind", kind) };
            if (back is not null) fields.Add(new("_back", back));
            return await Kit.Client.SendAsync(Kit.Post(url, Ann, Ann.FormToken, fields), TestContext.Current.CancellationToken);
        }

        public async Task<string> Lands(string url, string to, string? back, string kind = "")
        {
            var r = await Post(url, to, back, kind);
            Assert.Equal(HttpStatusCode.SeeOther, r.StatusCode);
            return r.Headers.Location!.OriginalString;
        }

        public Task<HttpResponseMessage> Get(string url, string? cookie) =>
            Kit.Client.SendAsync(Kit.Get(url, Ann.Token, extraCookie: cookie), TestContext.Current.CancellationToken);

        public ValueTask DisposeAsync() => Kit.DisposeAsync();
    }

    private static async Task<Run> StartAsync(TestDb db, Func<Base.Web.BaseAppOptions, Base.Web.BaseAppOptions>? options = null)
    {
        var kit = await StartAppKit.StartAsync(db, options: options, map: app => app.MapPages(
            t => t == typeof(CalendarPage) || t == typeof(ListPage) || t == typeof(ThingPage) || t == typeof(EditPage) || t == typeof(NextPage) || t == typeof(OpenPage) || t == typeof(OnlyPage) || t == typeof(BouncePage), typeof(BackTests).Assembly));
        return new(kit, await kit.AddPersonAsync("ann", "admin"));
    }

    [Fact]
    public async Task A_finished_post_goes_back_when_its_own_target_is_above_one_thing_or_a_place_and_stays_otherwise()
    {
        await using var db = await TestDb.CreateAsync();
        await using var run = await StartAsync(db);
        // (a) above the posted page, (b) a page of one thing, (c) a place of the app
        Assert.Equal("/probe-back?f=x", await run.Lands("/probe-back/5/edit", "/probe-back", "/probe-back?f=x"));
        Assert.Equal("/probe-back?f=x", await run.Lands("/probe-back/5/edit", "/probe-back/9", "/probe-back?f=x"));
        Assert.Equal("/probe-next", await run.Lands("/probe-back/5/edit", "/timeline", "/probe-next"));
        Assert.Equal("/probe-next", await run.Lands("/probe-back", "/", "/probe-next"));
        // a next step, the page itself, no notice, Onward, a public page: the target stays
        Assert.Equal("/probe-next", await run.Lands("/probe-back/5/edit", "/probe-next", "/probe-back?f=x"));
        Assert.Equal("/probe-back", await run.Lands("/probe-back", "/probe-back", "/probe-next"));
        Assert.Equal("/probe-back", await run.Lands("/probe-back/5/edit", "/probe-back", "/probe-next", "plain"));
        Assert.Equal("/probe-back", await run.Lands("/probe-back/5/edit", "/probe-back", "/probe-next", "onward"));
        Assert.Equal("/probe-back", await run.Lands("/probe-open", "/probe-back", "/probe-next"));
        // the first place is the target's own page: a query of the target's own wins, else the person's filter
        Assert.Equal("/probe-back?new=1", await run.Lands("/probe-back/5/edit", "/probe-back?new=1", "/probe-back?f=x"));
        Assert.Equal("/probe-back?f=x", await run.Lands("/probe-back/5/edit", "/probe-back", "/probe-back?f=x"));
        // without the field the answer is what it was, and nothing is kept for a later page
        var plain = await run.Post("/probe-back/5/edit", "/probe-back", null);
        Assert.Equal("/probe-back", plain.Headers.Location!.OriginalString);
        Assert.Null(StartAppKit.SetCookie(plain, Return).Header);
        // the field of a notification's button is its own
        var notice = await run.Kit.Client.SendAsync(run.Kit.Post("/probe-back/5/edit", run.Ann, run.Ann.FormToken, [new("to", "/probe-back"), new("_notice", "0"), new("_back", "/probe-next")]), TestContext.Current.CancellationToken);
        Assert.Equal("/probe-next", notice.Headers.Location!.OriginalString);
        Assert.Null(StartAppKit.SetCookie(notice, Return).Header);
    }

    [Theory]
    [InlineData("https://example.com/probe-next")]
    [InlineData("//example.com")]
    [InlineData("/\\example.com")]
    [InlineData("/api/me")]
    [InlineData("/setup")]
    [InlineData("/sign-in")]
    [InlineData("/connect/back")]
    [InlineData("/outside/done")]
    [InlineData("/probe-open")]
    [InlineData("/probe-only")]
    [InlineData("/probe-bounce")]
    [InlineData("/nothing-here")]
    [InlineData("/probe-back/x")]
    [InlineData("/probe-back/../api")]
    [InlineData("/probe-back/%2e%2e/api")]
    [InlineData("/probe-back?q=ä")]
    [InlineData("/probe-back?q=a b")]
    public async Task An_address_that_is_no_page_to_look_at_is_dropped_silently(string bad)
    {
        await using var db = await TestDb.CreateAsync();
        await using var run = await StartAsync(db);
        Assert.Equal("/probe-back", await run.Lands("/probe-back/5/edit", "/probe-back", bad));
        Assert.Equal("/probe-next", await run.Lands("/probe-back/5/edit", "/probe-back", bad + "\r\n/probe-next"));
    }

    [Fact]
    public async Task At_most_five_lines_of_at_most_2000_characters_count()
    {
        await using var db = await TestDb.CreateAsync();
        await using var run = await StartAsync(db);
        Assert.Equal("/probe-back", await run.Lands("/probe-back/5/edit", "/probe-back", "/probe-back?q=" + new string('a', 2000)));
        Assert.Equal("/probe-back", await run.Lands("/probe-back/5/edit", "/probe-back", "/a\n/b\n/c\n/d\n/e\n/probe-next"));
        Assert.Equal("/probe-next", await run.Lands("/probe-back/5/edit", "/probe-back", "/a\n/b\n/c\n/d\n/probe-next"));
    }

    [Fact]
    public async Task A_place_that_is_gone_leads_to_the_next_one_and_last_to_the_target_and_the_notice_stays()
    {
        await using var db = await TestDb.CreateAsync();
        await using var run = await StartAsync(db);
        var post = await run.Post("/probe-back/5/edit", "/probe-back", "/probe-back/0\n/probe-back/0?again\n/probe-next?f=1");
        Assert.Equal("/probe-back/0", post.Headers.Location!.OriginalString);
        var (cookie, header) = StartAppKit.SetCookie(post, Return);
        Assert.Contains("httponly", header!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", header!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("max-age=30", header!, StringComparison.OrdinalIgnoreCase);
        var hint = StartAppKit.SetCookie(post, Hint).Value;
        Assert.NotNull(hint);

        // a cookie made for another address (a second tab) is not used
        var other = await run.Get("/probe-back/0?other", Return + "=" + cookie);
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        Assert.Null(StartAppKit.SetCookie(other, Return).Header);

        var first = await run.Get("/probe-back/0", $"{Return}={cookie}; {Hint}={hint}");
        Assert.Equal("/probe-back/0?again", first.Headers.Location!.OriginalString);
        Assert.Null(StartAppKit.SetCookie(first, Hint).Header);          // the notice waits for a page that shows
        var second = await run.Get("/probe-back/0?again", $"{Return}={StartAppKit.SetCookie(first, Return).Value}; {Hint}={hint}");
        Assert.Equal("/probe-next?f=1", second.Headers.Location!.OriginalString);
        var shown = await run.Get("/probe-next?f=1", $"{Return}={StartAppKit.SetCookie(second, Return).Value}; {Hint}={hint}");
        Assert.Equal(HttpStatusCode.OK, shown.StatusCode);
        Assert.Equal("", StartAppKit.SetCookie(shown, Return).Value);       // a page that loads fine clears it
        Assert.Equal("", StartAppKit.SetCookie(shown, Hint).Value);

        // nothing left: the page's own target, and no cookie after it, so no loop
        var last = await run.Post("/probe-back/5/edit", "/probe-back", "/probe-back/0");
        var gone = await run.Get("/probe-back/0", Return + "=" + StartAppKit.SetCookie(last, Return).Value);
        Assert.Equal("/probe-back", gone.Headers.Location!.OriginalString);
        Assert.Equal("", StartAppKit.SetCookie(gone, Return).Value);
        // without a cookie the page that is gone says so, as ever
        Assert.Equal(HttpStatusCode.NotFound, (await run.Get("/probe-back/0", null)).StatusCode);
    }

    [Fact]
    public async Task The_frame_loads_the_script_and_marks_the_way_back_and_the_cross_of_a_card_that_is_the_page()
    {
        await using var db = await TestDb.CreateAsync();
        await using var run = await StartAsync(db);
        var thing = await (await run.Get("/probe-back/5", null)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Matches(@"<script type=""module"" src=""/a/[0-9a-f]{16}/c/Return\.js""", thing);
        Assert.Matches(@"<a [^>]*href=""/probe-back"" data-back[ =>]", thing);
        Assert.Matches(@"class=""sheet-head"">.*?<a [^>]*data-back[ =>]", thing);
        var over = await (await run.Get("/probe-back/5/edit", null)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Matches(@"class=""sheet-head"">(?:(?!</div>).)*</div>", over);
        Assert.DoesNotMatch(@"class=""sheet-head"">(?:(?!</div>).)*data-back", over);      // a window over its page: closing is the link it says
    }

    [Fact]
    public async Task The_arrow_stands_before_the_heading_of_every_page_with_the_side_menu_and_the_row_of_a_swapped_menu_says_what_it_closes()
    {
        await using var db = await TestDb.CreateAsync();
        await using var run = await StartAsync(db);
        async Task<string> Html(string url) => await (await run.Get(url, null)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        static string Arrow(string html) => Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<a class=\"head-arrow\"[^>]*>")).Value;

        // a page with a way back: usable, before the title of the first row; a page without: grey, no address
        var thing = await Html("/probe-back/5");
        Assert.Contains("href=\"/probe-back\" data-back", Arrow(thing));
        Assert.True(thing.IndexOf("class=\"head-arrow\"", StringComparison.Ordinal) < thing.IndexOf("class=\"shell-title\"", StringComparison.Ordinal));
        var grey = Arrow(await Html("/probe-next"));
        Assert.Contains("data-back aria-disabled=\"true\"", grey);
        Assert.DoesNotContain("href", grey);
        Assert.Matches(@"<script src=""/a/[0-9a-f]{16}/c/Arrow\.first\.js""></script>", thing);
        Assert.Matches(@"<link rel=""stylesheet"" href=""/a/[0-9a-f]{16}/c/Return\.css"">", thing);
        // no heading but a calendar's bar: at the start of the bar, and only there
        var calendar = await Html("/probe-calendar");
        Arrow(calendar);
        Assert.Matches("<div class=\"calbar[^\"]*\"[^>]*><a class=\"head-arrow\"", calendar);
        // the settings: the row of the swapped menu says what it closes; a way back to their list leads nowhere new on a computer
        var area = await Html("/settings/list");
        Assert.Matches("<a class=\"nav-item nav-back\"[^>]*>.{0,200}<span>Einstellungen schließen</span>", area);
        Assert.DoesNotContain("href", Arrow(area));
        // an entry of the side menu shows no arrow (decision 1172): the frame says so from the first byte; a page below one, or in no menu, keeps it
        static string Frame(string html) => System.Text.RegularExpressions.Regex.Match(html, "<div class=\"(shell[^\"]*)\"").Groups[1].Value;
        foreach (var entry in new[] { area, await Html("/settings/connections"), await Html("/settings/appearance") }) Assert.Contains("menu-page", Frame(entry));
        foreach (var page in new[] { thing, calendar, await Html("/probe-next") }) Assert.DoesNotContain("menu-page", Frame(page));
    }

    [Fact]
    public async Task A_page_without_the_side_menu_is_what_it_was()
    {
        await using var db = await TestDb.CreateAsync();
        await using var run = await StartAsync(db, o => o with { Frame = AppFrame.TopBar });
        var thing = await (await run.Get("/probe-back/5", null)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        foreach (var part in new[] { "head-arrow", "Arrow.first.js", "Return.css", "Einstellungen schließen" }) Assert.DoesNotContain(part, thing);
        var door = await (await run.Kit.Client.SendAsync(run.Kit.Get("/sign-in"), TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("head-arrow", door);
        Assert.DoesNotContain("Return.js", door);
    }

    [Fact]
    public async Task The_scripts_walk_of_the_history_is_a_pure_function()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-back-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "Return.mjs"), Repo.Read("src", "Base.Ui", "Components", "Return", "Return.js").Replace("'./dom.js'", "'./dom.mjs'").Replace("'./Step.js'", "'./Step.mjs'").Replace("'./LeaveGuard.js'", "'./LeaveGuard.mjs'").Replace("'./NewVersion.js'", "'./NewVersion.mjs'"));
            StepTests.Modules(dir.FullName);
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Script", "dom.js"), Path.Combine(dir.FullName, "dom.mjs"));
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Return", "Arrow.first.js"), Path.Combine(dir.FullName, "Arrow.first.js"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "back.test.mjs"), Path.Combine(dir.FullName, "back.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "back.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
