using System.Net;
using Base.Service;
using Base.Ui;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>The window that floats over a page (decision 930): written by the server in its state, only for the person it belongs to, its state posted with the session's token, the script's save answered with 204.</summary>
public class FloatWindowTests
{
    /// <summary>A made-up compose form: the window's body in the tests.</summary>
    private sealed class Draft : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Form); h.Set(Attr.Id, "compose"); h.Set(Attr.Method, "post"); h.Set(Attr.Action, "/settings");
            h.Open(Tag.Input); h.Set(Attr.NameOf, "subject"); h.Set(Attr.Value, "Lunch on Thursday");
            h.Close(Tag.Form);
        }
    }

    private sealed class Drafts : IFloatWindow
    {
        public Guid Owner;
        public bool Fail;
        public bool Shrunk;
        public ValueTask<FloatWindow?> OpenFor(RequestScope scope, Caller caller, CancellationToken ct)
        {
            if (Fail) throw new InvalidOperationException("broken");
            return ValueTask.FromResult(caller.UserId == Owner
                ? new FloatWindow
                {
                    Key = "d1", TitleText = "Reply", BarTitle = "Draft to Lena", Subtitle = "Lunch on Thursday", Body = new Draft(), FormId = "compose", SaveHref = "/settings", CloseHref = "/settings/close",
                    PageHref = "/account", ShrunkUnlessAsked = Shrunk,
                    Actions = [new("common.back", Ic.Send, WindowActionKind.Main) { Name = "do", Value = "send" }, new("common.close", Ic.Trash, WindowActionKind.Quiet) { Action = "/settings/discard" }],
                }
                : null);
        }
    }

    private const string Cookie = "startapp_window";

    private static Task<StartAppKit> Start(TestDb db, IFloatWindow? provider) => StartAppKit.StartAsync(db, configure: b => { if (provider is not null) b.Services.AddSingleton(provider); });

    private static async Task<string> PageWith(StartAppKit kit, string url, TestPerson who, string? cookie = null)
    {
        var req = kit.Get(url, who.Token);
        req.Headers.Add("Accept-Language", "en");
        if (cookie is not null) req.Headers.Add("Cookie", Cookie + "=" + cookie);
        var response = await kit.Client.SendAsync(req, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_window_that_is_shrunk_unless_asked_shows_its_bar_to_another_browser_and_on_a_phone_after_the_page_it_was_brought_up_on()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var drafts = new Drafts { Shrunk = true };
        await using var kit = await Start(db, drafts);
        var owner = await kit.AddPersonAsync("mia", "member");
        drafts.Owner = owner.Id;
        async Task<string> State(string? cookie, string agent)
        {
            var req = kit.Get("/settings", owner.Token);
            req.Headers.TryAddWithoutValidation("User-Agent", agent);
            if (cookie is not null) req.Headers.Add("Cookie", Cookie + "=" + cookie);
            var html = await (await kit.Client.SendAsync(req, TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            return System.Text.RegularExpressions.Regex.Match(html, "<b-window class=\"cw\" data-state=\"([a-z]+)\"").Groups[1].Value;
        }
        const string Computer = "Mozilla/5.0 (X11; Linux x86_64) Chrome/140 Safari/537.36", Phone = "Mozilla/5.0 (iPhone) Version/18 Mobile/15E148 Safari/604.1";

        Assert.Equal("small", await State(null, Computer));                 // another device
        Assert.Equal("small", await State("open.other", Computer));
        Assert.Equal("open", await State("open.d1", Computer));
        Assert.Equal("full", await State("full.d1", Computer));
        Assert.Equal("open", await State("open..f", Computer));             // ShowWindow
        Assert.Equal("open", await State("open..f", Phone));
        Assert.Equal("small", await State("open.d1", Phone));               // the next page of a phone
        Assert.Equal("small", await State("small.d1", Computer));
    }

    [Fact]
    public async Task Without_an_open_window_the_page_is_byte_for_byte_the_same_and_another_person_never_sees_it()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var drafts = new Drafts();
        await using var kit = await Start(db, drafts);
        var owner = await kit.AddPersonAsync("mia", "member");
        var other = await kit.AddPersonAsync("tom", "member");

        drafts.Owner = Guid.Empty;
        var none = await PageWith(kit, "/settings", owner);
        drafts.Fail = true;
        var broken = await PageWith(kit, "/settings", owner);
        drafts.Fail = false;
        drafts.Owner = owner.Id;
        var theirs = await PageWith(kit, "/settings", other);

        Assert.Equal(none, broken);
        foreach (var html in new[] { none, theirs })
        {
            Assert.DoesNotContain("b-window", html);
            Assert.DoesNotContain("FloatWindow", html);
            Assert.DoesNotContain("Lunch on Thursday", html);
        }
        var mine = await PageWith(kit, "/settings", owner);
        Assert.Contains("<b-window class=\"cw\" data-state=\"open\"", mine);
        Assert.Contains("FloatWindow.js", mine);
        // without the window the page is what an app without any provider writes
        await using var plain = await Start(db, null);
        Assert.Equal(none, await PageWith(plain, "/settings", owner));
        // the window's own page does not carry it
        Assert.DoesNotContain("b-window", await PageWith(kit, "/account", owner));
    }

    [Fact]
    public async Task The_server_writes_the_three_states_with_links_and_forms_that_work_without_script()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var drafts = new Drafts();
        await using var kit = await Start(db, drafts);
        var owner = await kit.AddPersonAsync("mia", "member");
        drafts.Owner = owner.Id;

        foreach (var state in new[] { "open", "full", "small" })
        {
            var html = await PageWith(kit, "/settings", owner, state + ".d1");
            Assert.Contains($"data-state=\"{state}\"", html);
            Assert.DoesNotContain("data-focus", html);
            Assert.Contains("role=\"dialog\" aria-modal=\"false\" aria-labelledby=\"cw-title-d1\"", html);
            Assert.Contains("action=\"/window\"", html);
            Assert.Contains("name=\"next\" value=\"/settings\"", html);
            Assert.Contains("formaction=\"/settings/close\"", html);
            Assert.Contains("data-save=\"/settings\" data-form=\"compose\"", html);
            Assert.Contains("Draft to Lena", html);
            Assert.DoesNotContain("autofocus", html[html.IndexOf("<b-window", StringComparison.Ordinal)..]);
        }
        // what comes from outside is read with care: another window's state, or none that is known, is open
        foreach (var cookie in new[] { "small.d2", "huge.d1", "small", "small.d1.f.x" })
            Assert.Contains("data-state=\"open\"", await PageWith(kit, "/settings", owner, cookie));
    }

    [Fact]
    public async Task The_state_is_posted_with_the_token_an_unknown_one_is_refused_and_opening_takes_the_focus_once()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var drafts = new Drafts();
        await using var kit = await Start(db, drafts);
        var owner = await kit.AddPersonAsync("mia", "member");
        drafts.Owner = owner.Id;

        var (small, _) = await kit.SendFormAsync("/window", owner, ("state", "small"), ("key", "d1"), ("next", "/settings"));
        Assert.Equal(HttpStatusCode.SeeOther, small.StatusCode);
        Assert.Equal("/settings", StartAppKit.Location(small));
        Assert.Equal("small.d1", StartAppKit.SetCookie(small, Cookie).Value);

        var (full, _) = await kit.SendFormAsync("/window", owner, ("state", "full"), ("key", "d1"), ("next", "https://example.com/"));
        Assert.Equal("/", StartAppKit.Location(full));
        Assert.Equal("full.d1.f", StartAppKit.SetCookie(full, Cookie).Value);
        var (quiet, _) = await kit.SendFormAsync("/window", owner, ("state", "full"), ("key", "d1"), ("quiet", "1"));
        Assert.Equal("full.d1", StartAppKit.SetCookie(quiet, Cookie).Value);
        Assert.Contains("data-focus", await PageWith(kit, "/settings", owner, "full.d1.f"));

        var (unknown, _) = await kit.SendFormAsync("/window", owner, ("state", "huge"), ("key", "d1"));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Null(StartAppKit.SetCookie(unknown, Cookie).Value);

        var noToken = kit.Post("/window", owner, null, [new("state", "small"), new("key", "d1")]);
        var refused = await kit.Client.SendAsync(noToken, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Null(StartAppKit.SetCookie(refused, Cookie).Value);
    }

    [Fact]
    public async Task The_scripts_save_posts_the_fields_with_the_token_and_is_answered_204()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await Start(db, null);
        var owner = await kit.AddPersonAsync("mia", "member");

        // /window stands for the app's save: a post that answers with a redirect
        var req = kit.Post("/window", owner, owner.FormToken, [new("state", "small"), new("key", "d1")], extra: (FloatWindows.SaveHeader, "1"));
        var saved = await kit.Client.SendAsync(req, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);

        var script = Repo.Read("src", "Base.Ui", "Components", "FloatWindow", "FloatWindow.js");
        Assert.Contains("new FormData(form)", script);          // the token field goes with the other fields
        Assert.Contains("'X-Base-Save': '1'", script);
        Assert.Contains("answer.status === 204", script);
        Assert.Contains("keepalive", script);
    }
}
