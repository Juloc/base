using System.Net;
using System.Text.Json;
using Base.Accounts;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// The door of an app for a desk with several accounts (decision 1156, AUTH-20): <c>desk_as</c> names the person the desk opens the app for. A session of that person goes on without the word; any other session, also one of the app's own password or passkey,
/// ends; only a whole page or frame load of this origin or site counts.
/// </summary>
public class DeskAsDoorTests
{
    private const string Sid = "startapp_sid", Sub = "22222222-0000-4000-8000-000000000001";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(StartAppKit Kit, TestPerson Person)> StartAsync(TestDb db, string? hubSub, bool hub = true)
    {
        var kit = await StartAppKit.StartAsync(db);
        var person = await kit.AddPersonAsync("ann", "member");
        if (hubSub is not null) await db.ExecAsync("update users set hub_sub = $2 where id = $1", person.Id, hubSub);
        if (hub) await kit.App.Services.GetRequiredService<HubSettingsStore>().SaveAsync("https://hub.example.com", "client-id", "a-made-up-secret", true, Ct);
        return (kit, person);
    }

    private static HttpRequestMessage Visit(StartAppKit kit, string url, string? token, string? site = "same-site", string? dest = "iframe", string? mode = "navigate", HttpMethod? method = null)
    {
        var r = new HttpRequestMessage(method ?? HttpMethod.Get, url);
        if (token is not null) r.Headers.Add("Cookie", Sid + "=" + token);
        if (site is not null) r.Headers.Add("Sec-Fetch-Site", site);
        if (dest is not null) r.Headers.Add("Sec-Fetch-Dest", dest);
        if (mode is not null) r.Headers.Add("Sec-Fetch-Mode", mode);
        return r;
    }

    private static Task<long> SessionsAsync(TestDb db) => db.ScalarAsync<long>("select count(*) from sessions");

    [Theory]
    [InlineData("iframe", "same-site")]
    [InlineData("document", "same-origin")]
    [InlineData("document", "none")]
    public async Task The_person_the_desk_expects_goes_on_without_the_word(string dest, string site)
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, ann) = await StartAsync(db, Sub);
        await using var _ = kit;
        var answer = await kit.Client.SendAsync(Visit(kit, "/account?tab=1&desk_as=" + Sub + "&x=a%20b", ann.Token, site, dest), Ct);
        Assert.Equal(HttpStatusCode.SeeOther, answer.StatusCode);
        Assert.Equal("/account?tab=1&x=a%20b", answer.Headers.Location!.OriginalString);
        Assert.Equal(1, await SessionsAsync(db));
    }

    [Theory]
    [InlineData("33333333-0000-4000-8000-000000000009")]          // another person of the hub
    [InlineData(null)]          // an account of the app's own password or passkey, not connected with the hub
    public async Task A_session_of_anybody_else_ends_on_the_server_and_in_the_browser(string? hubSub)
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, ann) = await StartAsync(db, hubSub);
        await using var _ = kit;
        var answer = await kit.Client.SendAsync(Visit(kit, "/account?desk_as=" + Sub, ann.Token), Ct);
        Assert.Equal(HttpStatusCode.SeeOther, answer.StatusCode);
        Assert.Equal("/account", answer.Headers.Location!.OriginalString);          // the next load is the silent sign-in of the app
        Assert.Equal(0, await SessionsAsync(db));
        Assert.Equal("", StartAppKit.SetCookie(answer, Sid).Value);
        Assert.Equal("\"cache\"", answer.Headers.GetValues("Clear-Site-Data").Single());          // never "storage": the app's worker and push stay
        var next = await kit.Client.SendAsync(Visit(kit, "/account", ann.Token), Ct);
        Assert.StartsWith("/sign-in", next.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("cross-site", "iframe", "navigate", "GET", "/account")]
    [InlineData(null, "iframe", "navigate", "GET", "/account")]
    [InlineData("same-site", "empty", "cors", "GET", "/account")]
    [InlineData("same-site", "image", "no-cors", "GET", "/account")]
    [InlineData("same-site", "document", "navigate", "POST", "/account")]
    [InlineData("same-site", "iframe", "navigate", "GET", "/api/live/items")]
    [InlineData("same-site", "iframe", "navigate", "GET", "/api/about")]
    public async Task Anything_but_a_page_load_of_this_site_is_left_alone(string? site, string dest, string mode, string method, string path)
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, ann) = await StartAsync(db, null);
        await using var _ = kit;
        using var answer = await kit.Client.SendAsync(Visit(kit, path + "?desk_as=" + Sub, ann.Token, site, dest, mode, new HttpMethod(method)), HttpCompletionOption.ResponseHeadersRead, Ct);
        Assert.Equal(1, await SessionsAsync(db));
        Assert.False(answer.Headers.Contains("Clear-Site-Data"));
    }

    [Fact]
    public async Task Without_a_connected_hub_or_without_a_session_nothing_happens()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, ann) = await StartAsync(db, null, hub: false);
        await using var _ = kit;
        Assert.Equal(HttpStatusCode.OK, (await kit.Client.SendAsync(Visit(kit, "/account?desk_as=" + Sub, ann.Token), Ct)).StatusCode);
        Assert.Equal(1, await SessionsAsync(db));
        await kit.App.Services.GetRequiredService<HubSettingsStore>().SaveAsync("https://hub.example.com", "client-id", "a-made-up-secret", true, Ct);
        var signedOut = await kit.Client.SendAsync(Visit(kit, "/account?desk_as=" + Sub, null), Ct);
        Assert.StartsWith("/sign-in", signedOut.Headers.Location!.OriginalString);          // as today: the sign-in page starts the silent sign-in
    }

    [Fact]
    public async Task The_about_answer_says_that_the_app_takes_the_word()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        using var about = JsonDocument.Parse(await kit.Client.GetStringAsync("/api/about", Ct));
        Assert.True(about.RootElement.GetProperty("embed").TryGetProperty("deskAs", out var takes) && takes.GetBoolean());
    }
}
