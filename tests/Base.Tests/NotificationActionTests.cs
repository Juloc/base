using System.Net;
using System.Text.RegularExpressions;
using Base.Accounts;
using Base.Data;
using Base.Ui;
using Base.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>The buttons of a notification (decision 949): which paths are taken, how they are shown, who sees them, what a press does, and that no other app ever places one.</summary>
public sealed class NotificationActionTests
{
    // a page of the start app that takes a post and needs nothing else: the notifications page itself (its "do=all" is harmless here)
    private const string Page = "/notifications";

    private static Notifier Of(StartAppKit kit) => kit.App.Services.GetRequiredService<Notifier>();

    private static NotificationDraft Ask(string? key = null, string path = Page + "?do=all") =>
        new("access.ask", "Ann asks", Key: key, Actions: [new("Allow <b>", path, "primary", Ic.Check, "access.answer"), new("Refuse & stop", path)]);

    private static async Task<string> Get(StartAppKit kit, TestPerson who, string path, bool part = false)
    {
        var req = kit.Get(path, who.Token);
        req.Headers.Add("Accept", "text/html");
        if (part) req.Headers.Add("X-Base-Part", "1");
        var response = await kit.Client.SendAsync(req, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await StartAppKit.Html(response);
    }

    private static Task<HttpResponseMessage> Press(StartAppKit kit, TestPerson who, long id, string back, string? token = null, bool noToken = false) =>
        kit.Client.SendAsync(kit.Post(Page, who, noToken ? null : token ?? who.FormToken, [new("do", "all"), new("_notice", id.ToString()), new("_back", back)]), TestContext.Current.CancellationToken);

    private static Task<long> Buttons(TestDb db, long id) => db.ScalarAsync<long>("select count(*) from notifications where id = $1 and actions is not null", id);

    [Theory]
    [InlineData("/requests/12", true)]
    [InlineData("/requests/12?answer=allow&x=a%20b", true)]
    [InlineData("//evil.example/x", false)]
    [InlineData("/\\evil.example", false)]
    [InlineData("https://example.com/x", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("requests", false)]
    [InlineData("", false)]
    [InlineData("/a\nb", false)]
    [InlineData("/a b", false)]
    [InlineData("/a#b", false)]
    [InlineData("/a/../b", false)]
    public void A_button_posts_only_to_a_path_of_this_server(string path, bool ok) => Assert.Equal(ok, NotificationRules.ActionPathOk(path));

    [Fact]
    public void A_wrong_button_is_refused_at_the_sender()
    {
        Assert.False(NotificationRules.ActionPathOk("/" + new string('a', NotificationRules.MaxLink)));
        static NotificationAction A(string text, string path, string kind = "outline", string? icon = null) => new(text, path, kind, icon);
        static NotificationDraft With(params NotificationAction[] a) => new("k", "t", Actions: a);
        Assert.Null(NotificationRules.Problem(With(A("Yes", "/a"), A("No", "/a", "outline", "x"))));
        Assert.Null(NotificationRules.Problem(With()));
        foreach (var wrong in new[]
        {
            With(A("Yes", "/a"), A("No", "/a"), A("Maybe", "/a")),
            With(A(" ", "/a")), With(A("a\nb", "/a")), With(A(new string('x', NotificationRules.MaxActionText + 1), "/a")),
            With(A("Yes", "https://example.com/")), With(A("Yes", "/a", "danger")), With(A("Yes", "/a", "outline", "Bad Icon")),
        }) Assert.NotNull(NotificationRules.Problem(wrong));
        // the purpose of a dangerous step the page takes: a plain word
        Assert.Null(NotificationRules.Problem(With(A("Yes", "/a") with { Confirms = "access.approve" })));
        Assert.NotNull(NotificationRules.Problem(With(A("Yes", "/a") with { Confirms = "Not a purpose" })));
    }

    [Fact]
    public async Task The_buttons_are_forms_with_the_token_in_the_list_the_panel_and_the_toast_and_their_words_are_text_only_for_the_own_person()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var ann = await kit.AddPersonAsync("Test Ann", "member", "en");
        var bob = await kit.AddPersonAsync("Test Bob", "member", "en");
        await Assert.ThrowsAsync<ArgumentException>(() => Of(kit).SendAsync(ann.Id, Ask(path: "//evil.example/"), TestContext.Current.CancellationToken));
        var id = await Of(kit).SendAsync(ann.Id, Ask(), TestContext.Current.CancellationToken);

        foreach (var (path, part) in new[] { (Page, false), ("/notifications/tray", true), ("/notifications/panel?next=/settings", true), ("/notifications/toast?next=/settings&id=" + id, true) })
        {
            var html = await Get(kit, ann, path, part);
            Assert.Equal(2, Regex.Count(html, @"<form method=""post"" action=""/notifications\?do=all""><input type=""hidden"" name=""_token"""));
            Assert.Contains("Allow &lt;b&gt;", html);
            Assert.Contains("Refuse &amp; stop", html);
            Assert.DoesNotContain("Allow <b>", html);
            Assert.Contains("name=\"_confirms\" value=\"access.answer\"", html);          // the purpose is stored with the button and travels with its press
            Assert.Contains("name=\"_notice\" value=\"" + id + "\"", html);
            Assert.Contains("name=\"_back\" value=\"" + (path.Contains("next=") ? "/settings" : Page) + "\"", html);
        }
        foreach (var path in new[] { Page, "/notifications/panel" }) Assert.DoesNotContain("_notice", await Get(kit, bob, path));

        // a part that arrives later brings the buttons' stylesheet with it (decision 862)
        var request = kit.Get("/notifications/toast?id=" + id, ann.Token);
        request.Headers.Add("X-Base-Part", "1");
        var part_ = await kit.Client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Contains("/c/NoticeAnswers.css", string.Join(",", part_.Headers.GetValues("X-Base-Styles")));
    }

    [Fact]
    public async Task A_press_needs_the_token_then_reads_the_notice_takes_its_buttons_and_brings_the_person_back()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var ann = await kit.AddPersonAsync("Test Ann", "member", "en");
        var bob = await kit.AddPersonAsync("Test Bob", "member", "en");
        var id = await Of(kit).SendAsync(ann.Id, Ask(), TestContext.Current.CancellationToken);

        // a GET does nothing, a post without the token is refused (SEC-04), another person's press changes nothing of Ann's
        await Get(kit, ann, Page + "?do=all&_notice=" + id);
        Assert.Equal(HttpStatusCode.Forbidden, (await Press(kit, ann, id, "/settings", noToken: true)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Press(kit, ann, id, "/settings", token: bob.FormToken)).StatusCode);
        await Press(kit, bob, id, "/settings");
        Assert.Equal(1, await Buttons(db, id));

        var done = await Press(kit, ann, id, "/settings");
        Assert.Equal(HttpStatusCode.SeeOther, done.StatusCode);
        Assert.Equal("/settings", done.Headers.Location!.OriginalString);
        Assert.Equal(0, await Buttons(db, id));
        Assert.Equal(1, await db.ScalarAsync<long>("select count(*) from notifications where id = $1 and read_at is not null", id));
        Assert.DoesNotContain("_notice", await Get(kit, ann, Page));

        // never to another server
        Assert.Equal(Page, (await Press(kit, ann, id, "//evil.example/")).Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task A_post_to_another_page_than_the_buttons_leaves_them_and_resolving_or_replacing_takes_them_away()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var ann = await kit.AddPersonAsync("Test Ann", "member", "en");
        var ct = TestContext.Current.CancellationToken;
        var other = await Of(kit).SendAsync(ann.Id, Ask(path: "/requests/1"), ct);
        await Press(kit, ann, other, "/settings");
        Assert.Equal(1, await Buttons(db, other));

        var first = await Of(kit).SendAsync(ann.Id, Ask("r1"), ct);
        var second = await Of(kit).SendAsync(ann.Id, new NotificationDraft("access.ask", "Over", Key: "r1"), ct);
        Assert.Equal(0, await Buttons(db, first));
        Assert.Equal(0, await Buttons(db, second));

        var asked = await Of(kit).SendAsync(ann.Id, Ask("r2"), ct);
        await Of(kit).ResolveAsync(ann.Id, "access.ask", "r2", ct);
        Assert.Equal(0, await Buttons(db, asked));
        Assert.Equal(1, await db.ScalarAsync<long>("select count(*) from notifications where id = $1 and read_at is not null", asked));
    }

    [Fact]
    public async Task A_notification_of_another_app_never_has_a_button()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var ann = await kit.AddPersonAsync("Test Ann", "member", "en");
        var ct = TestContext.Current.CancellationToken;
        var data = kit.App.Services.GetRequiredService<DataSources>();
        long dropped, forced;
        await using (var tx = await SqlTx.BeginAsync(data.Write, ct))
        {
            // what a hub does with another app's message: the store drops the buttons
            (dropped, _) = await NotificationStore.AddAsync(tx, ann.Id, "other-app", Ask(), ct);
            // and even a row that has them is shown without
            (forced, _) = await NotificationStore.AddAsync(tx, ann.Id, "other-app", Ask(), ct, ownActions: true);
            await tx.CommitAsync(ct);
        }
        Assert.Equal(0, await Buttons(db, dropped));
        foreach (var path in new[] { Page, "/notifications/panel", "/notifications/toast?id=" + forced })
        {
            var html = await Get(kit, ann, path);
            Assert.Contains("Ann asks", html);
            Assert.DoesNotContain("_notice", html);
        }
    }
}
