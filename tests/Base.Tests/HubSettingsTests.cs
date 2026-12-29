using System.Net;
using Base.Web;
using Base.Web.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// "Set once at the hub, valid everywhere" (decision 1138): what the hub sends about a person at sign-in and by its settings event, under the person's own settings and over the installation's and the device's. The refusals of the event come
/// first: it is a token on the door of the back-channel logout and must never be taken for another one.
/// </summary>
public partial class HubPageTests
{
    private static Dictionary<string, object> Sent(string? locale = "de", string? zone = "Europe/Berlin", string? scheme = "dark", string? accent = "#00897b", string? density = "compact")
    {
        var claims = new Dictionary<string, object>();
        if (locale is not null) claims["locale"] = locale;
        if (zone is not null) claims["zoneinfo"] = zone;
        var ui = new Dictionary<string, object>();
        if (scheme is not null) ui["scheme"] = scheme;
        if (accent is not null) ui["accent"] = accent;
        if (density is not null) ui["density"] = density;
        if (ui.Count > 0) claims["base_ui"] = ui;
        return claims;
    }

    private static Action<Dictionary<string, object>> With(Dictionary<string, object> sent) => claims => { foreach (var (k, v) in sent) claims[k] = v; };

    private static async Task<string> LayerAsync(World w) =>
        await w.Db.ScalarAsync<string>("select coalesce(string_agg(key || '=' || (value #>> '{}'), ' ' order by key), '') from hub_settings");

    private static Task<HttpResponseMessage> ChannelAsync(World w, params (string Name, string Value)[] fields) =>
        w.Http.SendAsync(new HttpRequestMessage(HttpMethod.Post, HubPaths.BackChannelLogout) { Content = new FormUrlEncodedContent(fields.Select(f => new KeyValuePair<string, string>(f.Name, f.Value))) },
            TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> EventAsync(World w, string token) => ChannelAsync(w, ("settings_token", token));

    private const string All = "accent=#00897b density=compact lang=de scheme=dark zone=Europe/Berlin";

    [Fact]
    public async Task The_settings_event_refuses_everything_but_a_fresh_token_of_the_hub_of_exactly_this_kind_used_once()
    {
        await using var w = await World.CreateAsync();
        var session = (await w.SignInAsync(tamper: With(Sent()))).Session!;
        Assert.Equal(All, await LayerAsync(w));
        var english = Sent("en", "Europe/London", "light", "#d32f2f", "airy");
        long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var refused = new Dictionary<string, string>
        {
            ["wrong signature"] = w.Hub.SettingsToken("sub-anna", english, signWith: w.Hub.OtherKey),
            ["wrong audience"] = w.Hub.SettingsToken("sub-anna", english, tamper: c => c["aud"] = "another-app"),
            ["wrong issuer"] = w.Hub.SettingsToken("sub-anna", english, tamper: c => c["iss"] = "https://hub.example.com"),
            ["old"] = w.Hub.SettingsToken("sub-anna", english, tamper: c => { c["iat"] = Now() - 600; c["exp"] = Now() + 60; }),
            ["expired"] = w.Hub.SettingsToken("sub-anna", english, tamper: c => { c["iat"] = Now() - 200; c["exp"] = Now() - 90; }),
            ["from the future"] = w.Hub.SettingsToken("sub-anna", english, tamper: c => c["iat"] = Now() + 600),
            ["no event"] = w.Hub.SettingsToken("sub-anna", english, tamper: c => c.Remove("events")),
            ["the logout event"] = w.Hub.SettingsToken("sub-anna", english, tamper: c => c["events"] = new Dictionary<string, object> { [HubTokens.LogoutEvent] = new Dictionary<string, object>() }),
            ["a nonce"] = w.Hub.SettingsToken("sub-anna", english, tamper: c => c["nonce"] = "n"),
            ["no sub"] = w.Hub.SettingsToken(null, english),
            ["no jti"] = w.Hub.SettingsToken("sub-anna", english, tamper: c => c.Remove("jti")),
            ["another type"] = w.Hub.SettingsToken("sub-anna", english, typ: "JWT"),
            ["a logout token"] = w.Hub.LogoutToken("sid-1", "sub-anna"),
            ["an ID token"] = w.Hub.IdTokenFor("sub-anna", TestHub.ClientId, tamper: c => { foreach (var (k, v) in english) c[k] = v; }),
        };
        foreach (var (what, token) in refused)
        {
            var answer = await EventAsync(w, token);
            Assert.True(answer.StatusCode == HttpStatusCode.BadRequest, what + ": " + answer.StatusCode);
            Assert.True(await LayerAsync(w) == All, what + " changed the layer");
        }
        // the other way round: a settings token is no logout token and ends no session
        Assert.Equal(HttpStatusCode.BadRequest, (await w.BackChannelAsync(w.Hub.SettingsToken("sub-anna", english))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ChannelAsync(w, ("settings_token", w.Hub.SettingsToken("sub-anna", english)), ("logout_token", w.Hub.LogoutToken("sid-1")))).StatusCode);
        Assert.True(await w.AliveAsync(session));
        Assert.Equal(All, await LayerAsync(w));

        // a person the app does not know: answered like an unknown logout, nothing changes
        Assert.Equal(HttpStatusCode.OK, (await EventAsync(w, w.Hub.SettingsToken("sub-stranger", english))).StatusCode);
        Assert.Equal(All, await LayerAsync(w));
        Assert.Equal(1, await w.CountAsync("select count(distinct sub) from hub_settings"));

        // a good one, once
        var once = w.Hub.SettingsToken("sub-anna", english);
        Assert.Equal(HttpStatusCode.OK, (await EventAsync(w, once)).StatusCode);
        Assert.Equal("accent=#d32f2f density=airy lang=en scheme=light zone=Europe/London", await LayerAsync(w));
        await EventAsync(w, w.Hub.SettingsToken("sub-anna", Sent()));
        Assert.Equal(HttpStatusCode.BadRequest, (await EventAsync(w, once)).StatusCode);
        Assert.Equal(All, await LayerAsync(w));
    }

    [Fact]
    public async Task Unknown_keys_and_bad_or_too_long_values_of_the_hub_are_dropped_and_what_is_not_set_is_cleared()
    {
        await using var w = await World.CreateAsync();
        await w.SignInAsync(tamper: c =>
        {
            c["locale"] = "de-AT"; c["zoneinfo"] = "Mars/Olympus"; c["default_lang"] = "de"; c["page_keys"] = "false";
            c["base_ui"] = new Dictionary<string, object> { ["scheme"] = "neon", ["accent"] = new string('a', 300), ["density"] = "app", ["page_keys"] = "false", ["lang"] = "en", ["trusted_proxies"] = "*" };
        });
        Assert.Equal("lang=de", await LayerAsync(w));
        foreach (var (claim, value) in new (string, object)[] { ("locale", "fr"), ("locale", "system"), ("locale", 7), ("zoneinfo", "device"), ("base_ui", "dark") })
        {
            await EventAsync(w, w.Hub.SettingsToken("sub-anna", new() { [claim] = value }));
            Assert.Equal("", await LayerAsync(w));
        }
        await EventAsync(w, w.Hub.SettingsToken("sub-anna", Sent()));
        await EventAsync(w, w.Hub.SettingsToken("sub-anna", Sent(zone: null, accent: null)));
        Assert.Equal("density=compact lang=de scheme=dark", await LayerAsync(w));
        // the next sign-in without a claim clears it too
        await w.SignInAsync(sid: "sid-2");
        Assert.Equal("", await LayerAsync(w));
    }

    [Fact]
    public async Task The_person_s_own_setting_wins_over_the_hub_s_which_wins_over_the_installation_s_and_a_person_without_the_hub_is_untouched()
    {
        await using var w = await World.CreateAsync();
        var ct = TestContext.Current.CancellationToken;
        var store = w.Kit.App.Services.GetRequiredService<SettingsStore>();
        var session = (await w.SignInAsync(tamper: With(Sent()))).Session!;
        var anna = await w.Db.ScalarAsync<Guid>("select id from users where hub_sub = 'sub-anna'");
        async Task<string> PageAsync(string cookie) => (await w.Kit.VisitAsync("/account", w.Cookie(cookie))).Html;

        var html = await PageAsync(session);
        Assert.Contains("<html lang=\"de\"", html);
        Assert.Contains("data-scheme=\"dark\"", html);
        Assert.Contains("data-density=\"compact\"", html);
        Assert.Contains("/accent/00897b.css", html);
        Assert.Contains("data-look=\"de|dark|#00897b|compact|Europe/Berlin\"", html);

        await store.SetAsync(anna, "lang", "\"en\"", ct);
        await store.SetAsync(anna, "accent", "\"app\"", ct);
        html = await PageAsync(session);
        Assert.Contains("<html lang=\"en\"", html);
        Assert.DoesNotContain("/accent/", html);          // the app's own colour, against the hub's
        Assert.Contains("data-scheme=\"dark\"", html);    // the rest still the hub's
        await store.DeleteAsync(anna, "lang", ct);
        Assert.Contains("<html lang=\"de\"", await PageAsync(session));

        var admin = (await w.Kit.VisitAsync("/account", w.Admin.Who)).Html;
        Assert.DoesNotContain("data-look", admin);
        Assert.DoesNotContain("data-scheme", admin);
    }

    [Fact]
    public async Task The_appearance_page_offers_as_at_the_hub_first_stores_another_choice_as_the_own_one_and_gives_it_up_again()
    {
        await using var w = await World.CreateAsync();
        var ct = TestContext.Current.CancellationToken;
        var session = (await w.SignInAsync(tamper: With(Sent(density: null)))).Session!;
        var who = w.Cookie(session);
        async Task<string> OwnAsync() => await w.Db.ScalarAsync<string>("select coalesce(string_agg(key || '=' || (value #>> '{}'), ' ' order by key), '') from user_settings s join users u on u.id = s.user_id where u.hub_sub = 'sub-anna'");
        async Task PostAsync(string scheme, string lang, string accent, string density, string zone)
        {
            var token = await w.FormTokenAsync("sid-1");
            var answer = await w.Http.SendAsync(w.Kit.Post("/settings/appearance", who, token, [new("scheme", scheme), new("lang", lang), new("accent", accent), new("accent_custom", "#888888"),
                new("accent_custom_was", "#888888"), new("density", density), new("zone", zone)]), ct);
            Assert.Equal(HttpStatusCode.SeeOther, answer.StatusCode);
        }

        var page = StartAppKit.Plain((await w.Kit.VisitAsync("/settings/appearance", who)).Html);
        Assert.Contains("Wie in Test Hub: Deutsch", page);
        Assert.Contains("Wie in Test Hub: Dunkel", page);
        var raw = (await w.Kit.VisitAsync("/settings/appearance", who)).Html;
        Assert.Matches("<label class=\"as-hub\"><input [^>]*value=\"hub\"[^>]*><span>Wie in Test Hub</span>", raw);      // in sight and without the number of the colour: the way back from a colour of one's own
        Assert.Contains("Wie in Test Hub: Berlin", page);
        Assert.Contains("Wie in Test Hub: Standard", page);

        await PostAsync("auto", "en", "", "normal", "device");
        Assert.Equal("accent=app density=normal lang=en scheme=auto zone=device", await OwnAsync());
        await PostAsync("hub", "hub", "hub", "hub", "hub");
        Assert.Equal("", await OwnAsync());

        Assert.DoesNotContain("Test Hub", (await w.Kit.VisitAsync("/settings/appearance", w.Admin.Who)).Html);
    }

    [Fact]
    public async Task Taking_the_link_to_the_hub_away_takes_what_the_hub_set_with_it()
    {
        await using var w = await World.CreateAsync();
        await w.SignInAsync(tamper: With(Sent()));
        Assert.Equal(All, await LayerAsync(w));
        await w.Kit.App.Services.GetRequiredService<HubSettingsStore>().ClearAsync(TestContext.Current.CancellationToken);
        Assert.Equal("", await LayerAsync(w));
    }
}
