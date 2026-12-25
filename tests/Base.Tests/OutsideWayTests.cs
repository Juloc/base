using System.Buffers;
using System.Text;
using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;
using Base.Ui;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>Decision 1054: what stands between a person and the connect, and the part that says it.</summary>
public class OutsideWayTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class World : IAsyncDisposable
    {
        public required TestDb Db;
        public required StartAppKit Kit;
        public required TestGoogleHub Hub;
        public required TestPerson Anna, Ben;

        public static async Task<World> CreateAsync()
        {
            var db = await TestDb.CreateAsync(migrate: false);
            var kit = await StartAppKit.StartAsync(db, options: o => o with { Outside = new OutsideOptions([OutsideDoorTests.Provider()]) });
            return new World { Db = db, Kit = kit, Hub = await TestGoogleHub.StartAsync(), Anna = await kit.AddPersonAsync("anna", "admin"), Ben = await kit.AddPersonAsync("ben", "viewer") };
        }

        public async Task LinkAsync(string[] scopes)
        {
            await Kit.App.Services.GetRequiredService<HubKeyStore>().SaveAsync(Hub.Url, null, TestGoogleHub.Key, Ct);
            await using var tx = await SqlTx.BeginAsync(Kit.App.Services.GetRequiredService<DataSources>().Write, Ct);
            await Kit.App.Services.GetRequiredService<AppConnectionStore>().SaveAsync(tx, Hub.Url, "hub", "Test Hub", Hub.Url, null, scopes, "app-1", null, null, null, ConnectRules.Hash(TestGoogleHub.Key), null, null, Ct);
            await tx.CommitAsync(Ct);
        }

        public async Task<OutsideWay> ReadAsync(TestPerson who)
        {
            await using var scope = Kit.App.Services.CreateAsyncScope();
            var request = scope.ServiceProvider.GetRequiredService<RequestScope>();
            request.Enter();
            await request.ResolveCallerAsync(who.Token, Ct);
            var done = await request.Run(scope.ServiceProvider.GetRequiredService<ReadOutsideWay>(), new OutsideProviderInput("google"), Ct);
            Assert.True(done.Ok, done.Error?.Code);
            return done.Value;
        }

        public async ValueTask DisposeAsync()
        {
            await Hub.DisposeAsync();
            await Kit.DisposeAsync();
            await Db.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_look_asks_the_hub_again_after_a_minute_at_most_twelve_times_an_hour_so_a_removed_access_shows_at_once()
    {
        await using var w = await World.CreateAsync();
        await w.LinkAsync(["signin", "google"]);
        var clock = w.Kit.Accounts.Clock;
        Assert.Equal(OutsideWayKind.Ready, (await w.ReadAsync(w.Anna)).Kind);
        clock.Advance(TimeSpan.FromSeconds(59));
        await w.ReadAsync(w.Anna);
        Assert.Single(w.Hub.Calls);                       // the answer is not a minute old

        for (var i = 0; i < OutsideHubClient.LooksPerHour; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(61));
            // what is not a look waits its ten minutes
            await w.Kit.App.Services.GetRequiredService<OutsideClientResolver>().ResolveAsync("google", Ct);
            Assert.Equal(1 + i, w.Hub.Calls.Count);
            await w.ReadAsync(w.Anna);
            Assert.Equal(2 + i, w.Hub.Calls.Count);
        }
        clock.Advance(TimeSpan.FromSeconds(61));
        await w.ReadAsync(w.Anna);
        Assert.Equal(1 + OutsideHubClient.LooksPerHour, w.Hub.Calls.Count);          // the cap of the hour is used up

        clock.Advance(TimeSpan.FromHours(1));
        w.Hub.Answer = (_, _) => Microsoft.AspNetCore.Http.Results.Json(new { error = new { code = "forbidden" } }, statusCode: 403);
        Assert.Equal(OutsideWayKind.NeedsHubRight, (await w.ReadAsync(w.Anna)).Kind);          // taken away at the hub: the very look shows it
    }

    [Fact]
    public async Task No_hub_a_missing_right_a_hub_without_a_client_and_ready_are_told_apart()
    {
        await using var w = await World.CreateAsync();
        var way = await w.ReadAsync(w.Anna);
        Assert.Equal((OutsideWayKind.NoHub, true), (way.Kind, way.MayAllow));
        Assert.Equal("/settings/outside/google/setup", way.GuidePath);

        // the hub's own "no right": the page asks it although the connection does not name the right (decision 1060)
        w.Hub.Answer = (_, _) => Microsoft.AspNetCore.Http.Results.Json(new { error = new { code = "forbidden" } }, statusCode: 403);
        await w.LinkAsync(["signin"]);
        way = await w.ReadAsync(w.Anna);
        Assert.Equal((OutsideWayKind.NeedsHubRight, "Test Hub", w.Hub.Url), (way.Kind, way.Hub, way.HubUrl));
        Assert.False((await w.ReadAsync(w.Ben)).MayAllow);
        Assert.Single(w.Hub.Calls);                       // Ben's page came within the twenty seconds: not asked again

        w.Hub.Answer = (_, _) => Microsoft.AspNetCore.Http.Results.StatusCode(404);
        await w.LinkAsync(["signin", "google"]);
        Assert.Equal(OutsideWayKind.HubHasNone, (await w.ReadAsync(w.Anna)).Kind);

        w.Hub.Answer = null;
        w.Kit.App.Services.GetRequiredService<OutsideHubClient>().AskAgain();
        Assert.Equal(OutsideWayKind.Ready, (await w.ReadAsync(w.Anna)).Kind);
    }

    [Fact]
    public async Task An_API_that_is_off_is_told_and_only_the_settings_permission_gets_the_address_at_Google()
    {
        await using var w = await World.CreateAsync();
        await w.Kit.App.Services.GetRequiredService<OutsideStore>().SetClientAsync("google", "client-id.example", "client-secret-value", Ct);
        var state = w.Kit.App.Services.GetRequiredService<GoogleApiState>();
        var handler = new HttpMessageInvoker(new GoogleApiOffHandler(state, new GoogleApiOffTests.Answers(() => GoogleApiOffTests.Refusal(GoogleApiOffTests.Disabled))));
        await handler.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://tasks.googleapis.com/tasks/v1/users/@me/lists"), Ct);
        Assert.Equal(OutsideWayKind.Ready, (await w.ReadAsync(w.Anna)).Kind);          // an API this app does not use says nothing

        await handler.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/drive/v3/about"), Ct);
        Assert.Equal(OutsideWayKind.Ready, (await w.ReadAsync(w.Anna)).Kind);          // the test provider's scope is not a Drive scope either
    }

    [Fact]
    public async Task The_way_of_an_app_that_uses_Drive_names_it_and_links_only_who_may()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var drive = OutsideProviders.Google(["https://www.googleapis.com/auth/drive.readonly"], "/settings/google", OutsideDoorTests.Who);
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { Outside = new OutsideOptions([drive]) });
        var (anna, ben) = (await kit.AddPersonAsync("anna", "admin"), await kit.AddPersonAsync("ben", "viewer"));
        await kit.App.Services.GetRequiredService<OutsideStore>().SetClientAsync("google", "client-id.example", "client-secret-value", Ct);
        var state = kit.App.Services.GetRequiredService<GoogleApiState>();
        var handler = new HttpMessageInvoker(new GoogleApiOffHandler(state, new GoogleApiOffTests.Answers(() => GoogleApiOffTests.Refusal(GoogleApiOffTests.Disabled))));
        await handler.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/drive/v3/about"), Ct);

        async Task<OutsideWay> ReadAsync(TestPerson who)
        {
            await using var scope = kit.App.Services.CreateAsyncScope();
            var request = scope.ServiceProvider.GetRequiredService<RequestScope>();
            request.Enter();
            await request.ResolveCallerAsync(who.Token, Ct);
            return (await request.Run(scope.ServiceProvider.GetRequiredService<ReadOutsideWay>(), new OutsideProviderInput("google"), Ct)).Value;
        }

        var admin = await ReadAsync(anna);
        Assert.Equal((OutsideWayKind.ApiOff, "google.api.drive", "https://console.cloud.google.com/apis/library/drive.googleapis.com?project=123456789012"), (admin.Kind, admin.ApiNameKey, admin.EnableUrl));
        var other = await ReadAsync(ben);
        Assert.Equal((OutsideWayKind.ApiOff, (string?)null), (other.Kind, other.EnableUrl));
    }

    [Fact]
    public void An_API_that_is_off_is_one_sentence_with_the_key_to_Google_and_a_key_to_try_again()
    {
        var way = new OutsideWay(OutsideWayKind.ApiOff, true) { ApiNameKey = "google.api.drive", EnableUrl = "https://console.cloud.google.com/apis/library/drive.googleapis.com" };
        var html = Render(way);
        Assert.Contains("Google Drive is off", html);
        Assert.Contains("href=\"https://console.cloud.google.com/apis/library/drive.googleapis.com\"", html);
        Assert.Contains("target=\"_blank\"", html);
        Assert.Contains("action=\"/outside/google/connect\"", html);
        Assert.Contains("Try again", html);

        var other = Render(way with { MayAllow = false });
        Assert.DoesNotContain("console.cloud.google.com", other);
        Assert.Contains("Ask the admin", other);
        Assert.Contains("Try again", other);
    }

    private static string Render(OutsideWay way)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts([("outside.need_right", "{name} needs a right"), ("outside.allow", "Allow"), ("outside.ask_admin", "Ask the admin"), ("outside.hub_none", "No {name}"), ("outside.open_hub", "Open hub"), ("outside.not_set_up", "{name} not set up"), ("outside.guide", "Guide"), ("outside.api_off", "{name} is off"), ("outside.turn_on", "Turn on"), ("outside.try_again", "Try again"), ("google.api.drive", "Google Drive")]));
        new OutsideMissing(way, "google").Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void The_part_shows_one_key_to_who_may_and_a_sentence_to_who_may_not()
    {
        Assert.Equal("", Render(new OutsideWay(OutsideWayKind.Ready, true)));
        var html = Render(new OutsideWay(OutsideWayKind.NeedsHubRight, true));
        Assert.Contains("Google needs a right", html);
        Assert.Contains("href=\"/settings/outside/google/allow\"", html);
        html = Render(new OutsideWay(OutsideWayKind.NeedsHubRight, false));
        Assert.DoesNotContain("<a ", html);
        Assert.Contains("Ask the admin", html);
        html = Render(new OutsideWay(OutsideWayKind.HubHasNone, false, "Hub", "https://hub.example.com"));
        Assert.Contains("href=\"https://hub.example.com/settings/google\"", html);
        Assert.Contains("target=\"_blank\"", html);
        html = Render(new OutsideWay(OutsideWayKind.NoHub, true, GuidePath: "/settings/outside/google/setup"));
        Assert.Contains("href=\"/settings/outside/google/setup\"", html);
        Assert.Contains("Ask the admin", Render(new OutsideWay(OutsideWayKind.NoHub, false, GuidePath: "/settings/outside/google/setup")));
    }
}
