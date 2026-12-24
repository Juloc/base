using Microsoft.Extensions.Logging;
using Base.Accounts;
using System.Net;
using Base.Core;
using Base.Data;
using Base.Ui;
using Base.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using StartApp;

namespace Base.Tests;

/// <summary>A host with a page of its own beside base: base's middleware only for base's requests (<c>app.UseWhen(BaseApp.IsBaseRequest, b =&gt; b.UseBase())</c>).</summary>
public class BranchHostTests
{
    private const string Plain = "/old/plain", Broken = "/old/broken";

    /// <summary>The start app as a host that serves it beside two pages of its own; <paramref name="branch"/> false leaves base's middleware out.</summary>
    private static async Task<(WebApplication App, HttpClient Client)> HostAsync(TestDb db, bool branch = true, Func<BaseAppOptions, BaseAppOptions>? options = null,
        Action<WebApplication>? built = null, TestLogs? logs = null)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ApplicationName = typeof(StartAppHost).Assembly.GetName().Name });
        builder.Configuration["BASE_DB"] = db.ConnectionString;
        builder.Configuration["BASE_SECRET_KEY"] = TestKeys.Key;
        builder.Configuration["BASE_SETUP_CODE"] = TestKeys.SetupCode;
        builder.WebHost.UseTestServer();
        var appOptions = StartAppHost.Options with { Setup = null };
        builder.AddBase((options ?? (o => o))(appOptions));
        if (logs is not null) builder.Logging.AddProvider(logs);
        var app = builder.Build();
        built?.Invoke(app);
        if (branch) app.UseWhen(BaseApp.IsBaseRequest, b => b.UseBase());
        app.MapGet(Plain, () => "old");
        app.MapGet(Broken, string () => throw new InvalidOperationException("the host's own fault"));
        app.MapBase();
        await app.StartBaseAsync();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return (app, app.GetTestClient());
    }

    private static HttpRequestMessage Browser(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("Accept", "text/html");
        return request;
    }

    private static bool Has(HttpResponseMessage response, string header) => response.Headers.Contains(header);

    [Fact]
    public async Task The_apps_step_after_the_migrations_runs_before_the_first_setup_is_offered()
    {
        await using var db = await TestDb.CreateAsync();
        var logs = new TestLogs();
        WebApplication? host = null;
        var (app, _) = await HostAsync(db, logs: logs, built: a => host = a, options: o => o with
        {
            AfterMigrations = async () => Assert.True((await host!.Services.GetRequiredService<PeopleImport>()
                .ImportAsync("ada", TestAccounts.LegacyHash("old password from the other system"), "admin", blocked: false)).Ok),
        });
        await using var _ = app;

        Assert.DoesNotContain("FIRST SETUP", logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_hosts_own_endpoint_gets_no_header_of_base_and_its_exception_passes_base_by()
    {
        await using var db = await TestDb.CreateAsync();
        var (app, client) = await HostAsync(db);
        await using var _ = app;

        var plain = await client.SendAsync(Browser(Plain), TestContext.Current.CancellationToken);
        Assert.Equal("old", await plain.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        foreach (var header in new[] { "Content-Security-Policy", "Cross-Origin-Opener-Policy", "Referrer-Policy" }) Assert.False(Has(plain, header), header);

        // no boundary of base: the exception reaches the host (the test server hands it to the caller)
        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => client.SendAsync(Browser(Broken), TestContext.Current.CancellationToken));
        Assert.Contains("the host's own fault", thrown.ToString());

        // nor base's page for an unknown address
        var unknown = await client.SendAsync(Browser("/old/nothing"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("", await unknown.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_page_of_base_has_its_headers_its_session_check_its_error_page_and_the_form_token()
    {
        await using var db = await TestDb.CreateAsync();
        var (app, client) = await HostAsync(db);
        await using var _ = app;
        var accounts = new TestAccounts(db);
        var (_, token, _) = await accounts.SetUpAsync();

        var door = await client.SendAsync(Browser("/sign-in"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, door.StatusCode);
        foreach (var header in new[] { "Content-Security-Policy", "Cross-Origin-Opener-Policy", "Referrer-Policy" }) Assert.True(Has(door, header), header);

        var stranger = await client.SendAsync(Browser("/account"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.SeeOther, stranger.StatusCode);
        Assert.StartsWith("/sign-in", stranger.Headers.Location!.OriginalString);

        var signedIn = Browser("/account");
        signedIn.Headers.Add("Cookie", StartAppKit.Cookie + "=" + token);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(signedIn, TestContext.Current.CancellationToken)).StatusCode);

        // base's error page, with base's headers (an entry that is not there)
        var missing = Browser($"/items/{Guid.NewGuid()}");
        missing.Headers.Add("Cookie", StartAppKit.Cookie + "=" + token);
        var error = await client.SendAsync(missing, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
        Assert.Contains("auth-card", await error.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.True(Has(error, "Content-Security-Policy"));

        // a form of the signed-in person without its token is refused
        var post = new HttpRequestMessage(HttpMethod.Post, "/items/new") { Content = new FormUrlEncodedContent([new("title", "x")]) };
        post.Headers.Add("Cookie", StartAppKit.Cookie + "=" + token);
        post.Headers.Add("Origin", "http://localhost");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(post, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Without_base_s_middleware_no_endpoint_of_base_answers()
    {
        await using var db = await TestDb.CreateAsync();
        var (app, client) = await HostAsync(db, branch: false);
        await using var _ = app;

        var endpoints = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
        var ofBase = endpoints.Where(BaseEndpoint.Is).ToList();
        // everything but the host's two pages is marked
        Assert.Equal([Broken, Plain], endpoints.Except(ofBase).Select(e => e.RoutePattern.RawText!).Order());
        Assert.True(ofBase.Count > 40, ofBase.Count.ToString());

        foreach (var endpoint in ofBase)
        {
            var path = "/" + string.Join('/', endpoint.RoutePattern.PathSegments.Select(s => string.Concat(s.Parts.Select(p => p is Microsoft.AspNetCore.Routing.Patterns.RoutePatternLiteralPart l ? l.Content : p is Microsoft.AspNetCore.Routing.Patterns.RoutePatternSeparatorPart sep ? sep.Content : "00000000-0000-0000-0000-000000000000"))));
            foreach (var method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods)
            {
                var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), TestContext.Current.CancellationToken);
                // a route constraint the made-up value does not meet is a 404 of routing: nothing ran either
                Assert.True(response.StatusCode is HttpStatusCode.InternalServerError or HttpStatusCode.NotFound, $"{method} {path}: {(int)response.StatusCode}");
                Assert.Equal("", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            }
        }
        Assert.Equal(HttpStatusCode.InternalServerError, (await client.GetAsync("/sign-in", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Plain, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task An_own_door_of_the_host_is_a_base_request_and_the_forwarding_of_the_host_stays_its_own()
    {
        await using var db = await TestDb.CreateAsync();
        var (app, client) = await HostAsync(db, options: o => o with { Doors = [new ApiDoor("/api/tv", _ => ValueTask.FromResult(false), 1024)] });
        await using var _ = app;

        // no such endpoint, but under the door: base's middleware answers for it
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/tv/anything", TestContext.Current.CancellationToken)).StatusCode);
        // base changes no forwarding option of the host: a host's own UseForwardedHeaders believes this machine only
        var forwarded = app.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
        Assert.Equal(ForwardedHeaders.None, forwarded.ForwardedHeaders);
        Assert.DoesNotContain(forwarded.KnownIPNetworks, n => n.PrefixLength == 0);
    }

    [Fact]
    public async Task The_app_caps_its_pools_and_the_connection_string_wins()
    {
        const string bare = "Host=127.0.0.1;Database=x";
        static int Size(NpgsqlDataSource source) => new NpgsqlConnectionStringBuilder(source.ConnectionString).MaxPoolSize;
        await using (var capped = Database.CreatePair(bare, poolSize: 7)) Assert.Equal((7, 7), (Size(capped.Write), Size(capped.Read)));
        await using (var open = Database.CreatePair(bare)) Assert.Equal((100, 100), (Size(open.Write), Size(open.Read)));
        await using (var named = Database.CreatePair(bare + ";Maximum Pool Size=12", poolSize: 7)) Assert.Equal((12, 12), (Size(named.Write), Size(named.Read)));
    }

    [Theory]
    [InlineData(null, "from-code")]
    [InlineData("from-env", "from-env")]
    public void The_data_folder_of_the_app_holds_while_BASE_DATA_is_not_set(string? variable, string expected)
    {
        var root = Path.Combine(Path.GetTempPath(), "base-data-" + Guid.NewGuid().ToString("N"));
        try
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Configuration["BASE_DATA"] = variable is null ? null : Path.Combine(root, variable);
            builder.AddBase(StartAppHost.Options with { DataFolder = Path.Combine(root, "from-code") });
            Assert.True(Directory.Exists(Path.Combine(root, expected)), "the secret key was not made in " + expected);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }
}
