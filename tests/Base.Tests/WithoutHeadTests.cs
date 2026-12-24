using System.Net;
using Base.Service;
using Base.Ui;
using Base.Web;
using Microsoft.AspNetCore.Builder;

namespace Base.Tests;

/// <summary>A page with <c>WithoutHead()</c> writes its own heading: the shell's first row writes no title for it (so it stands once); a normal page still gets it, and the document title stays.</summary>
public class WithoutHeadTests
{
    [Page("/probe-headless", Permissions.Session)]
    public sealed class HeadlessProbePage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.Title("settings.title").WithoutHead();
    }

    [Page("/probe-headed", Permissions.Session)]
    public sealed class HeadedProbePage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.Title("settings.title");
    }

    [Page("/probe-unseen", Permissions.Session)]
    public sealed class UnseenProbePage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.HeadUnseen().HeadUnseen().Title("settings.title");          // the title may come later, and a second call adds nothing
    }

    [Page("/probe-unseen-of", Permissions.Session)]
    public sealed class UnseenTextProbePage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.TitleOf("A <named> thing").Add(new Text("after")).HeadUnseen();
    }

    [Page("/probe-inbar", Permissions.Session)]
    public sealed class InBarProbePage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.Title("settings.title").HeadInBar();
    }

    [Fact]
    public async Task A_title_in_the_bar_is_written_for_the_phone_only_with_one_unseen_heading_and_no_page_head()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, map: app => app.MapPages(t => t == typeof(InBarProbePage) || t == typeof(HeadedProbePage), typeof(WithoutHeadTests).Assembly));
        var person = await kit.AddPersonAsync("Test Person", "member", "en");
        var ct = TestContext.Current.CancellationToken;

        var html = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/probe-inbar", person.Token), ct));
        Assert.Equal(1, Headings(html));
        Assert.Contains("<h1 class=\"sr-only\">", html);
        Assert.Contains("class=\"shell-title bar-only\"", html);
        Assert.DoesNotContain("page-head", html.Split("<body", 2)[1]);
        Assert.DoesNotContain("bar-only", await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/probe-headed", person.Token), ct)));
        var topBar = Repo.Read("src", "Base.Ui", "Components", "TopBar", "TopBar.css");
        Assert.Contains(".shell-title.shell-title.bar-only { display: none; }", topBar);
        Assert.Contains("> .shell-main > .page:not(:has(> .calbar)) { padding-top: var(--s6); }", topBar);     // the room above the first card (a calendar bar starts where its page starts), never in a desk window
    }

    private static int Headings(string html) => html.Split("<h1").Length - 1;

    [Fact]
    public async Task An_unseen_head_writes_the_title_once_as_a_heading_at_the_start_and_names_the_page_in_the_phones_bar()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, map: app => app.MapPages(t => t == typeof(UnseenProbePage) || t == typeof(UnseenTextProbePage) || t == typeof(HeadlessProbePage), typeof(WithoutHeadTests).Assembly));
        var person = await kit.AddPersonAsync("Test Person", "member", "en");

        var byKey = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/probe-unseen", person.Token), TestContext.Current.CancellationToken));
        Assert.Equal(1, Headings(byKey));
        Assert.Contains("<h1 class=\"sr-only\">", byKey);
        Assert.Contains("class=\"shell-title bar-only\"", byKey);      // on a phone the bar has the page's name; a wide screen leaves it out (TopBar.css)
        Assert.DoesNotContain("page-head", byKey.Split("<body", 2)[1]);

        var byText = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/probe-unseen-of", person.Token), TestContext.Current.CancellationToken));
        Assert.Equal(1, Headings(byText));
        Assert.Contains("aria-hidden=\"true\">A &lt;named&gt; thing</div>", byText);          // the bar takes its words from the page's title
        Assert.True(byText.IndexOf("<h1 class=\"sr-only\">A &lt;named&gt; thing</h1>", StringComparison.Ordinal) is var at && at > 0 && at < byText.IndexOf("after", at, StringComparison.Ordinal));

        var without = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/probe-headless", person.Token), TestContext.Current.CancellationToken));
        Assert.Equal(0, Headings(without));                             // WithoutHead writes no heading: the page brings its own
    }

    [Fact]
    public async Task A_page_without_a_head_writes_no_shell_title_and_a_normal_page_still_does()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, map: app => app.MapPages(t => t == typeof(HeadlessProbePage) || t == typeof(HeadedProbePage), typeof(WithoutHeadTests).Assembly));
        var person = await kit.AddPersonAsync("Test Person", "member", "en");
        var ct = TestContext.Current.CancellationToken;

        var headless = await kit.Client.SendAsync(kit.Get("/probe-headless", person.Token), ct);
        Assert.Equal(HttpStatusCode.OK, headless.StatusCode);
        var headlessHtml = await headless.Content.ReadAsStringAsync(ct);
        Assert.DoesNotContain("shell-title", headlessHtml.Split("<body", 2)[1]);
        Assert.Contains("<title>", headlessHtml);                       // the document title stays

        var headed = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/probe-headed", person.Token), ct));
        Assert.Contains("class=\"shell-title\"", headed);
    }

    [Fact]
    public void On_a_computer_an_empty_first_row_is_not_drawn_even_when_the_page_has_a_way_back()
    {
        // the first row never draws its back key on a computer, so a page with a way back, no title and no actions (a details page with WithoutHead) must not keep an empty row above it
        var topBar = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "TopBar", "TopBar.css"));
        Assert.Contains(".shell:not(.topbar, .in-desk) > .shell-body > .shell-head:not(:has(> .shell-title, > .top-slot > :not(.slot-phone), > .top-acts)), ", topBar);     // a phone-only slot (Jularr's medium switch) does not keep the row either
        Assert.DoesNotContain(".shell-head:not(.has-back, :has(", topBar);
        var notify = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Notify", "Notify.css"));
        Assert.Contains(".shell-head > :not(.menu), .shell-head.has-back .shell-title { display: none; }", notify);     // the reason: the back key is hidden there
    }
}
