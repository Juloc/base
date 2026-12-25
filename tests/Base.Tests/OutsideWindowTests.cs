using System.Net;
using Base.Ui;
using Base.Web;
using World = Base.Tests.OutsideDoorTests.World;

namespace Base.Tests;

/// <summary>Decision 1054: a connect in a window of its own (<c>window=1</c>), the page that ends it, the answer for a frame and the script's limits.</summary>
public class OutsideWindowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpResponseMessage> PostAsync(World w, TestPerson? who, string? token, params (string, string)[] fields) =>
        await w.Kit.Client.SendAsync(w.Kit.Post("/outside/google/connect", who, token, fields.ToDictionary(f => f.Item1, f => f.Item2)), Ct);

    private static async Task<Uri> Gone(HttpResponseMessage r) => World.GoneOn(r, await r.Content.ReadAsStringAsync(Ct));

    private static async Task<(string State, string Cookie)> BeginInWindowAsync(World w)
    {
        var res = await PostAsync(w, w.Anna, w.Anna.FormToken, ("window", "1"));
        var state = System.Web.HttpUtility.ParseQueryString((await Gone(res)).Query)["state"]!;
        return (state, StartAppKit.SetCookie(res, OutsideDoorTests.FlowCookie).Value!);
    }

    [Fact]
    public async Task A_window_flow_marks_the_cookie_and_comes_back_on_the_window_page_with_a_fixed_word()
    {
        await using var w = await World.CreateAsync();
        var (state, cookie) = await BeginInWindowAsync(w);
        Assert.Equal(state + ".w", cookie);
        var (res, html) = await w.CallbackAsync($"code=c&state={Uri.EscapeDataString(state)}&next=https://evil.example", cookie);
        Assert.Equal("/outside/window?outside=google&result=ready", World.GoneOn(res, html).PathAndQuery);
        Assert.DoesNotContain("evil", html);
    }

    [Theory]
    [InlineData("error=access_denied&", "denied")]
    [InlineData("", "failed")]                                              // no code
    public async Task A_refusal_in_a_window_says_its_word_there_too(string extra, string word)
    {
        await using var w = await World.CreateAsync();
        var (state, cookie) = await BeginInWindowAsync(w);
        var (res, html) = await w.CallbackAsync($"{extra}state={Uri.EscapeDataString(state)}", cookie);
        Assert.Equal("/outside/window?outside=google&result=" + word, World.GoneOn(res, html).PathAndQuery);
    }

    [Fact]
    public async Task The_state_is_still_compared_whole_with_the_window_mark()
    {
        await using var w = await World.CreateAsync();
        var (state, _) = await BeginInWindowAsync(w);
        var (res, html) = await w.CallbackAsync($"code=c&state={Uri.EscapeDataString(state)}", state[..^1] + ".w");
        Assert.Equal("/outside/window?outside=google&result=failed", World.GoneOn(res, html).PathAndQuery);
        Assert.Equal(0, await w.Count("select count(*) from outside_flows"));
    }

    [Fact]
    public async Task A_window_start_without_a_client_ends_on_the_window_page()
    {
        await using var w = await World.CreateAsync(client: false);
        Assert.Equal("/outside/window?outside=google&result=noclient", (await Gone(await PostAsync(w, w.Anna, w.Anna.FormToken, ("window", "1")))).PathAndQuery);
    }

    [Fact]
    public async Task A_window_without_the_frames_session_opens_the_app_and_starts_nothing()
    {
        await using var w = await World.CreateAsync();
        Assert.Equal("/settings/google", (await Gone(await PostAsync(w, null, w.Anna.FormToken, ("window", "1")))).PathAndQuery);
        Assert.Equal("/settings/google", (await Gone(await PostAsync(w, w.Anna, "not-the-token", ("window", "1")))).PathAndQuery);
        Assert.Equal(0, await w.Count("select count(*) from outside_flows"));
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(w, w.Anna, "not-the-token")).StatusCode);       // without the mark as before
    }

    [Fact]
    public async Task The_window_page_is_public_takes_only_a_provider_and_a_fixed_word_and_sends_on_to_the_landing()
    {
        await using var w = await World.CreateAsync();
        var res = await w.Kit.Client.SendAsync(w.Kit.Get("/outside/window?outside=google&result=ready"), Ct);
        var html = await res.Content.ReadAsStringAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("<b-outdone data-outside=\"google\" data-result=\"ready\"></b-outdone>", html);
        Assert.Contains("href=\"/settings/google?outside=google&amp;result=ready\"", html);
        res = await w.Kit.Client.SendAsync(w.Kit.Get("/outside/window?outside=google&result=allowed&go=1"), Ct);
        Assert.True((int)res.StatusCode is 302 or 303);
        Assert.Equal("/settings/google?outside=google&result=allowed", res.Headers.Location!.ToString());
        foreach (var bad in new[] { "outside=google&result=https://evil.example", "outside=//evil.example&result=ready", "outside=google", "outside=google&result=ready&result=ready" })
        {
            res = await w.Kit.Client.SendAsync(w.Kit.Get("/outside/window?" + bad + "&go=1"), Ct);
            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        }
        // the page only passes on: it spends no hint of the page that waits
        var hinted = await w.Kit.Client.SendAsync(w.Kit.Get("/outside/window?outside=google&result=failed", null, null, "startapp_hint=x"), Ct);
        Assert.DoesNotContain(hinted.Headers.TryGetValues("Set-Cookie", out var set) ? set : [], c => c.StartsWith("startapp_hint=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_a_provider_there_is_no_window_page()
    {
        await using var w = await World.CreateAsync(provider: false, client: false);
        var res = await w.Kit.Client.SendAsync(w.Kit.Get("/outside/window?outside=google&result=ready"), Ct);
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    private static async Task<(HttpResponseMessage Response, string Html)> FramePostAsync(World w, string cookie = "", string dest = "iframe")
    {
        var r = w.Kit.Post("/outside/google/connect", cookie.Length == 0 ? w.Anna : null, w.Anna.FormToken, new Dictionary<string, string>());
        if (cookie.Length > 0) r.Headers.Add("Cookie", cookie);
        r.Headers.Add("Sec-Fetch-Dest", dest);
        var res = await w.Kit.Client.SendAsync(r, Ct);
        return (res, await res.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task A_form_sent_inside_a_frame_is_answered_with_one_button_that_opens_a_new_tab()
    {
        await using var w = await World.CreateAsync();
        var (res, html) = await FramePostAsync(w);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.DoesNotContain("http-equiv=\"refresh\"", html);
        var link = System.Text.RegularExpressions.Regex.Match(html, "<a [^>]*href=\"(https://[^\"]*)\"[^>]*>");
        Assert.True(link.Success, html);
        Assert.Equal("accounts.google.com", new Uri(WebUtility.HtmlDecode(link.Groups[1].Value)).Host);
        Assert.Contains("target=\"_blank\"", link.Value);
        Assert.Contains("noopener", link.Value);
        var state = System.Web.HttpUtility.ParseQueryString(new Uri(WebUtility.HtmlDecode(link.Groups[1].Value)).Query)["state"]!;
        Assert.Equal(state, StartAppKit.SetCookie(res, OutsideDoorTests.FlowCookie).Value);       // no window mark: the tab ends on the landing page
        Assert.Equal(1, await w.Count("select count(*) from outside_flows"));
    }

    [Fact]
    public async Task A_form_sent_at_top_level_moves_on_as_before()
    {
        await using var w = await World.CreateAsync();
        var (res, html) = await FramePostAsync(w, dest: "document");
        Assert.Equal("accounts.google.com", World.GoneOn(res, html).Host);
    }

    [Fact]
    public async Task The_frame_of_another_site_with_its_own_session_is_sent_to_the_app_in_a_new_tab_and_starts_nothing()
    {
        await using var w = await World.CreateAsync();
        var (res, html) = await FramePostAsync(w, cookie: "startapp_fsid=" + w.Anna.Token);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Contains("href=\"/settings/google\"", html);
        Assert.DoesNotContain("google.com", html);
        Assert.Equal(0, await w.Count("select count(*) from outside_flows"));
    }

    [Fact]
    public void The_scripts_messages_are_fixed_words_and_the_address_is_the_servers()
    {
        var js = Repo.Read("src", "Base.Ui", "Components", "OutsideConnect", "OutsideConnect.js");
        Assert.Contains("window.top !== window", js);
        Assert.Contains("if (!needsWindow()) return;", js);
        Assert.Contains("if (!WORDS.includes(m.data)) return;", js);                    // the waiting page ignores anything else
        Assert.Contains("location.assign(this.dataset.go + '&result=' + m.data)", js);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(js, @"location\.assign"));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(js, @"window\.open\("));
        Assert.True(js.IndexOf("window.open(", StringComparison.Ordinal) > js.IndexOf("addEventListener('submit'", StringComparison.Ordinal));      // only from a press
        // a page listens only after its own press
        Assert.True(js.IndexOf("new BroadcastChannel", StringComparison.Ordinal) > js.IndexOf("addEventListener('submit'", StringComparison.Ordinal));
        Assert.DoesNotContain("requestSubmit", js);
    }
}
