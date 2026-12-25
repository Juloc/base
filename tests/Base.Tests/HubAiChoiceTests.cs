using System.Net;
using System.Security.Cryptography;
using System.Reflection;
using Base.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>The hub reads and sets a person's two AI switches (decision 1064): only its signed order, only these two settings, only that person.</summary>
public sealed class HubAiChoiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class World : IAsyncDisposable
    {
        public required TestDb Db;
        public required StartAppKit Kit;
        public required TestGoogleHub Hub;
        public required TestPerson Anna, Ben;

        public static async Task<World> CreateAsync(bool linkHub = true, bool offByDefault = true)
        {
            var db = await TestDb.CreateAsync(migrate: false);
            var kit = await StartAppKit.StartAsync(db, options: o => o with { AiToolsOffByDefault = offByDefault, Outside = new OutsideOptions([OutsideDoorTests.Provider()]) });
            var w = new World { Db = db, Kit = kit, Hub = await TestGoogleHub.StartAsync(), Anna = await kit.AddPersonAsync("anna", "member"), Ben = await kit.AddPersonAsync("ben", "member") };
            if (linkHub) await w.Get<HubSettingsStore>().SaveAsync(w.Hub.Url, TestGoogleHub.SignInClient, "secret-0000", true, Ct);
            await db.ExecAsync("update users set hub_sub = 'sub-' || name");
            return w;
        }

        public T Get<T>() where T : notnull => Kit.App.Services.GetRequiredService<T>();

        public DateTimeOffset Now => Kit.Accounts.Clock.GetUtcNow();

        /// <summary>An order as the hub signs it; everything can be made wrong on purpose.</summary>
        public string Token(string action = "status", string sub = "sub-anna", bool? enabled = null, bool? tools = null, Action<Dictionary<string, object>>? tamper = null, string typ = "ai-choice+jwt", ECDsa? key = null) =>
            Hub.GrantToken(action, sub, Now, c =>
            {
                if (enabled is { } e) c["enabled"] = e;
                if (tools is { } t) c["tools"] = t;
                tamper?.Invoke(c);
            }, typ, key);

        public async Task<(HttpStatusCode Status, string Body, string? Cache)> PostAsync(string token, string path = HubPaths.AiChoice, params (string, string)[] more)
        {
            var res = await Kit.Client.PostAsync(path, new FormUrlEncodedContent([new("token", token), .. more.Select(m => new KeyValuePair<string, string>(m.Item1, m.Item2))]), Ct);
            return (res.StatusCode, await res.Content.ReadAsStringAsync(Ct), res.Headers.CacheControl?.ToString());
        }

        public async Task<string> OkAsync(string token)
        {
            var (status, body, cache) = await PostAsync(token);
            Assert.True(status == HttpStatusCode.OK, status + " " + body);
            Assert.Equal("no-store", cache);
            return body;
        }

        public Task<long> Count(string sql) => Db.ScalarAsync<long>(sql);

        public Task<long> Stored() => Count("select count(*) from user_settings where key in ('ai.enabled', 'ai.tools')");

        public async ValueTask DisposeAsync()
        {
            await Hub.DisposeAsync();
            await Kit.DisposeAsync();
            await Db.DisposeAsync();
        }
    }

    private static string Answer(bool enabled, bool tools, bool linked = false) =>
        $"{{\"ai\":true,\"linked\":{(linked ? "true" : "false")},\"enabled\":{(enabled ? "true" : "false")},\"tools\":{(tools ? "true" : "false")}}}";

    [Fact]
    public async Task Status_says_the_four_facts_and_stores_nothing()
    {
        await using var w = await World.CreateAsync();
        Assert.Equal(Answer(enabled: false, tools: false), await w.OkAsync(w.Token()));
        Assert.Equal(0, await w.Stored());
        Assert.Equal(0, await w.Count("select count(*) from account_audit where event = 'hub.ai_choice'"));
        await w.Get<HubKeyStore>().SaveAiAsync("https://ai.example.com", null, "test-ai-key-0000", Ct);
        Assert.Equal(Answer(enabled: false, tools: false, linked: true), await w.OkAsync(w.Token()));
    }

    [Fact]
    public async Task Without_a_stored_value_the_tools_switch_is_the_apps_default()
    {
        await using var w = await World.CreateAsync(offByDefault: false);
        Assert.Equal(Answer(enabled: false, tools: true), await w.OkAsync(w.Token()));
    }

    [Fact]
    public async Task Set_writes_one_or_both_of_the_two_switches_of_that_person_with_a_history_line()
    {
        await using var w = await World.CreateAsync();
        Assert.Equal(Answer(enabled: true, tools: false), await w.OkAsync(w.Token("set", enabled: true)));
        Assert.Equal(1, await w.Stored());                                              // the other one is not touched
        Assert.Equal(Answer(enabled: true, tools: true), await w.OkAsync(w.Token("set", tools: true)));
        Assert.Equal(Answer(enabled: false, tools: false), await w.OkAsync(w.Token("set", enabled: false, tools: false)));
        Assert.Equal("false \"off\"", await w.Db.ScalarAsync<string>("select string_agg(value::text, ' ' order by key) from user_settings where user_id = $1", w.Anna.Id));
        Assert.Equal(0, await w.Count("select count(*) from user_settings where user_id <> (select id from users where name = 'anna')"));
        Assert.Equal(0, await w.Count("select count(*) from instance_settings where key like 'ai.%'"));
        Assert.Equal(3, await w.Count("select count(*) from account_audit where event = 'hub.ai_choice' and user_name = 'anna'"));
        Assert.Equal("enabled=off tools=off", await w.Db.ScalarAsync<string>("select detail from account_audit where event = 'hub.ai_choice' order by id desc limit 1"));
        // the person's history names it
        var page = await w.Kit.VisitAsync("/account", w.Anna);
        Assert.Contains("The AI switches were changed in JulOS", StartAppKit.Plain(page.Html));
    }

    [Fact]
    public async Task A_person_without_a_usable_account_is_a_404_and_nothing_is_made()
    {
        await using var w = await World.CreateAsync();
        var people = await w.Count("select count(*) from users");
        foreach (var token in new[] { w.Token(sub: "sub-nobody"), w.Token("set", "sub-nobody", enabled: true) })
        {
            var (status, body, _) = await w.PostAsync(token);
            Assert.Equal(HttpStatusCode.NotFound, status);
            Assert.Contains("hub.no_person", body);
        }
        await w.Db.ExecAsync("update users set state = 'blocked' where name = 'anna'");
        Assert.Equal(HttpStatusCode.NotFound, (await w.PostAsync(w.Token("set", enabled: true))).Status);
        Assert.Equal(people, await w.Count("select count(*) from users"));
        Assert.Equal(0, await w.Stored());
    }

    [Fact]
    public async Task A_token_that_is_not_exactly_the_order_is_a_400_and_changes_nothing()
    {
        await using var w = await World.CreateAsync();
        var now = w.Now.ToUnixTimeSeconds();
        string Set(Action<Dictionary<string, object>>? tamper = null, string typ = "ai-choice+jwt", ECDsa? key = null) => w.Token("set", enabled: true, tamper: tamper, typ: typ, key: key);
        var bad = new (string Why, string Token)[]
        {
            ("not a token", "abc"), ("typ JWT", Set(typ: "JWT")), ("typ with application/", Set(typ: "application/ai-choice+jwt")), ("typ in capitals", Set(typ: "AI-Choice+JWT")),
            ("typ of a statement", Set(typ: "tool+jwt")), ("a google-grant token", w.Hub.GrantToken("status", "sub-anna", w.Now)),
            ("a google-grant typ", Set(typ: "google-grant+jwt")), ("a logout token", Set(c => { c.Remove("action"); c.Remove("enabled"); c["events"] = new Dictionary<string, object> { [HubTokens.LogoutEvent] = new Dictionary<string, object>() }; }, "logout+jwt")),
            ("another key", Set(key: w.Hub.OtherKey)), ("another audience", Set(c => c["aud"] = "another-app")), ("an audience list", Set(c => c["aud"] = new[] { TestGoogleHub.SignInClient, "another-app" })),
            ("another hub", Set(c => c["iss"] = "http://127.0.0.1:1")),
            ("expired", Set(c => { c["iat"] = now - 600; c["exp"] = now - 480; })), ("lives too long", Set(c => c["exp"] = now + 121)), ("from the future", Set(c => { c["iat"] = now + 600; c["exp"] = now + 660; })),
            ("no iat", Set(c => c.Remove("iat"))), ("no exp", Set(c => c.Remove("exp"))), ("no jti", Set(c => c.Remove("jti"))), ("no sub", Set(c => c.Remove("sub"))), ("no action", Set(c => c.Remove("action"))),
            ("unknown action", Set(c => c["action"] = "revoke")), ("set without a value", w.Token("set")), ("status with a value", w.Token("status", enabled: true)),
            ("a text as value", Set(c => c["enabled"] = "true")), ("a number as value", Set(c => c["tools"] = 1)), ("null as value", Set(c => c["tools"] = null!)),
            ("another claim", Set(c => c["limit"] = 100)), ("another person's id beside sub", Set(c => c["person"] = "sub-ben")),
        };
        foreach (var (why, token) in bad)
        {
            var (status, _, cache) = await w.PostAsync(token);
            Assert.True(status == HttpStatusCode.BadRequest, why + ": " + status);
            Assert.Equal("no-store", cache);
        }
        // a value beside the signed token, a second token, a query: refused, whatever the token says
        Assert.Equal(HttpStatusCode.BadRequest, (await w.PostAsync(w.Token(), more: ("enabled", "true"))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await w.PostAsync(Set(), more: ("tools", "true"))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await w.PostAsync(Set(), more: ("token", Set()))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await w.PostAsync(Set(), HubPaths.AiChoice + "?tools=true")).Status);
        Assert.Equal(0, await w.Stored());
        Assert.Equal(0, await w.Count("select count(*) from account_audit where event = 'hub.ai_choice'"));
    }

    [Fact]
    public async Task An_order_works_once_and_at_no_other_door_of_the_hub()
    {
        await using var w = await World.CreateAsync();
        var once = w.Token("set", enabled: true);
        Assert.Equal(HttpStatusCode.BadRequest, (await w.PostAsync(once, HubPaths.GoogleGrant)).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await w.Kit.Client.PostAsync(HubPaths.BackChannelLogout, new FormUrlEncodedContent([new("logout_token", once)]), Ct)).StatusCode);
        Assert.Equal(0, await w.Stored());
        await w.OkAsync(once);
        await w.Db.ExecAsync("delete from user_settings where key = 'ai.enabled'");
        Assert.Equal(HttpStatusCode.BadRequest, (await w.PostAsync(once)).Status);
        Assert.Equal(0, await w.Stored());
        Assert.Equal(HttpStatusCode.BadRequest, (await w.PostAsync(w.Hub.GrantToken("status", "sub-anna", w.Now))).Status);
    }

    [Fact]
    public async Task No_session_no_access_token_and_no_tool_opens_it_and_there_is_no_cors()
    {
        await using var w = await World.CreateAsync();
        var (bearer, _) = await ToolDoorTests.TokenAsync(w.Db, w.Anna.Id);
        var req = new HttpRequestMessage(HttpMethod.Post, HubPaths.AiChoice) { Content = new FormUrlEncodedContent([new("enabled", "true"), new("form_token", w.Anna.FormToken)]) };
        req.Headers.Add("Cookie", StartAppKit.Cookie + "=" + w.Anna.Token);
        req.Headers.Add("Authorization", "Bearer " + bearer);
        req.Headers.Add("Origin", w.Kit.Origin);
        Assert.Equal(HttpStatusCode.BadRequest, (await w.Kit.Client.SendAsync(req, Ct)).StatusCode);

        // a signed order works with a browser's cookie beside it too, and acts for the person it names only
        var signed = new HttpRequestMessage(HttpMethod.Post, HubPaths.AiChoice) { Content = new FormUrlEncodedContent([new("token", w.Token("set", "sub-ben", enabled: true))]) };
        signed.Headers.Add("Cookie", StartAppKit.Cookie + "=" + w.Anna.Token);
        signed.Headers.Add("Origin", "https://evil.example.com");
        var res = await w.Kit.Client.SendAsync(signed, Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.False(res.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.Equal(w.Ben.Id, await w.Db.ScalarAsync<Guid>("select user_id from user_settings where key = 'ai.enabled'"));

        var preflight = new HttpRequestMessage(HttpMethod.Options, HubPaths.AiChoice);
        preflight.Headers.Add("Origin", "https://evil.example.com");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        Assert.False((await w.Kit.Client.SendAsync(preflight, Ct)).Headers.Contains("Access-Control-Allow-Origin"));
        Assert.NotEqual(HttpStatusCode.OK, (await w.Kit.Client.GetAsync(HubPaths.AiChoice, Ct)).StatusCode);
        Assert.DoesNotContain(w.Get<ToolCatalog>().All, t => t.Name.Contains("ai_choice", StringComparison.Ordinal));
        Assert.Equal(DoorProof.Signature, RawDoors.All.Single(d => d.Path == HubPaths.AiChoice).Proof);
        Assert.Contains(HubPaths.AiChoice, RawDoors.Reserved);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("switched off")]
    public async Task An_app_without_a_hub_has_no_such_door(string how)
    {
        await using var w = await World.CreateAsync(linkHub: how != "none");
        if (how != "none") await w.Db.ExecAsync("update instance_settings set value = 'false'::jsonb where key = 'hub.enabled'");
        Assert.Equal(HttpStatusCode.NotFound, (await w.PostAsync(w.Token("set", enabled: true))).Status);
        Assert.Equal(0, await w.Stored());
    }

    [Fact]
    public async Task The_door_takes_sixty_a_window_from_one_address()
    {
        await using var w = await World.CreateAsync();
        for (var i = 0; i < 60; i++) Assert.Equal(HttpStatusCode.BadRequest, (await w.PostAsync("abc")).Status);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await w.PostAsync(w.Token("set", enabled: true))).Status);
        Assert.Equal(0, await w.Stored());
    }

    [Fact]
    public async Task A_switch_the_app_does_not_have_is_not_stored_and_tools_is_null_without_a_tool_that_changes_data()
    {
        await using var w = await World.CreateAsync();
        var noAi = new AiUse(w.Get<BaseAppOptions>() with { Assembly = Assembly.Load("Base.PartsFixtureA"), PartAssemblies = [] });
        Assert.False(noAi.Uses);
        Assert.True(w.Get<AiUse>().Uses);          // the start app asks the AI on its own page

        await using var scope = w.Kit.App.Services.CreateAsyncScope();
        var door = ActivatorUtilities.CreateInstance<HubAiChoice>(scope.ServiceProvider, noAi, ToolCatalog.Build([]));
        var body = new FormUrlEncodedContent([new("token", w.Token("set", enabled: true, tools: true))]);
        var answer = new MemoryStream();
        var ctx = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        ctx.Request.Method = "POST";
        ctx.Request.ContentType = "application/x-www-form-urlencoded";
        ctx.Request.Body = await body.ReadAsStreamAsync(Ct);
        ctx.Response.Body = answer;
        await (await door.HandleAsync(ctx)).ExecuteAsync(ctx);
        Assert.Equal("{\"ai\":false,\"linked\":false,\"enabled\":false,\"tools\":null}", System.Text.Encoding.UTF8.GetString(answer.ToArray()));
        Assert.Equal(0, await w.Stored());
        Assert.Equal(0, await w.Count("select count(*) from account_audit where event = 'hub.ai_choice'"));
    }
}
