using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Base.Tests;

/// <summary>
/// The Google door of a hub for the tests (<c>GET /api/apps/v1/google-client</c>, JulOS decision 144): Bearer app key, the answer <c>200 {clientId, clientSecret, version}</c>, <c>401</c>, <c>403</c>, <c>404 {"error":"not_set"}</c> or <c>429</c>.
/// What it answers is set per test (<see cref="Answer"/>); every call is kept, and so is every visit to <c>/elsewhere</c> (where a redirect would lead).
/// </summary>
internal sealed class TestGoogleHub : IAsyncDisposable
{
    public const string Key = "test-google-key-0000-aaaa";
    public const string ClientId = "hub-client-id.example";
    public const string ClientSecret = "HUB-CLIENT-SECRET-NOT-FOR-LOGS";

    public sealed record Call(string Method, string Authorization);
    public sealed record Return(string Authorization, string Body);

    private WebApplication? _app;
    public string Url { get; private set; } = "";
    public List<Call> Calls { get; } = [];
    public int Elsewhere { get; private set; }

    /// <summary>The starts an app registered (<c>POST /api/apps/v1/google-return</c>).</summary>
    public List<Return> Returns { get; } = [];
    /// <summary>The hub's public address, when it is not the one the app calls it at.</summary>
    public string? PublicUrl { get; set; }
    /// <summary>The answer to a registration; null: <c>200</c> with the hub's one return address.</summary>
    public Func<HttpContext, IResult>? ReturnAnswer { get; set; }
    /// <summary>How long a registration takes to be answered.</summary>
    public TimeSpan ReturnDelay { get; set; }

    /// <summary>The answer to a call (its number from 1); null: <c>200</c> with the client and <see cref="Version"/>.</summary>
    public Func<HttpContext, int, IResult>? Answer { get; set; }
    public string Id { get; set; } = ClientId;
    public string Secret { get; set; } = ClientSecret;
    public long Version { get; set; } = 1;

    public static async Task<TestGoogleHub> StartAsync()
    {
        var hub = new TestGoogleHub();
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        hub.Map(app);
        await app.StartAsync();
        hub.Url = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/');
        hub._app = app;
        return hub;
    }

    public const string SignInClient = "app-signin-client";
    private const string Kid = "google-test-key";
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public ECDsa OtherKey { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>The hub's order about its grant, signed as the hub signs a logout token. Everything can be made wrong on purpose.</summary>
    public string GrantToken(string action, string sub, DateTimeOffset now, Action<Dictionary<string, object>>? tamper = null, string typ = "google-grant+jwt", ECDsa? signWith = null)
    {
        var claims = new Dictionary<string, object>
        {
            ["iss"] = Url, ["aud"] = SignInClient, ["sub"] = sub, ["action"] = action,
            ["iat"] = now.ToUnixTimeSeconds(), ["exp"] = now.ToUnixTimeSeconds() + 120, ["jti"] = Rnd.Hex(),
        };
        tamper?.Invoke(claims);
        var credentials = new SigningCredentials(new ECDsaSecurityKey(signWith ?? _key) { KeyId = Kid }, SecurityAlgorithms.EcdsaSha256);
        return new JsonWebTokenHandler().CreateToken(JsonSerializer.Serialize(claims), credentials, new Dictionary<string, object> { ["typ"] = typ });
    }

    private void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/.well-known/openid-configuration", () => Results.Json(new Dictionary<string, object>
        {
            ["issuer"] = Url, ["authorization_endpoint"] = Url + "/oidc/authorize", ["token_endpoint"] = Url + "/oidc/token", ["jwks_uri"] = Url + "/oidc/jwks",
        }));
        app.MapGet("/oidc/jwks", () =>
        {
            var p = _key.ExportParameters(false);
            return Results.Json(new { keys = new[] { new { kty = "EC", crv = "P-256", x = Base64UrlEncoder.Encode(p.Q.X!), y = Base64UrlEncoder.Encode(p.Q.Y!), kid = Kid, use = "sig", alg = "ES256" } } });
        });
        app.MapGet("/api/apps/v1/google-client", (HttpContext ctx) =>
        {
            int n;
            lock (Calls) { Calls.Add(new Call(ctx.Request.Method, ctx.Request.Headers.Authorization.ToString())); n = Calls.Count; }
            ctx.Response.Headers.CacheControl = "no-store";
            if (ctx.Request.Headers.Authorization.ToString() != "Bearer " + Key) return Results.Json(new { error = "unauthorized" }, statusCode: 401);
            if (Answer is { } answer) return answer(ctx, n);
            return Results.Json(new { clientId = Id, clientSecret = Secret, version = Version });
        });
        app.MapPost("/api/apps/v1/google-return", async (HttpContext ctx) =>
        {
            using var reader = new StreamReader(ctx.Request.Body);
            var body = await reader.ReadToEndAsync();
            lock (Returns) Returns.Add(new Return(ctx.Request.Headers.Authorization.ToString(), body));
            if (ReturnDelay > TimeSpan.Zero) await Task.Delay(ReturnDelay, ctx.RequestAborted);
            ctx.Response.Headers.CacheControl = "no-store";
            if (ctx.Request.Headers.Authorization.ToString() != "Bearer " + Key) return Results.Json(new { error = "unauthorized" }, statusCode: 401);
            return ReturnAnswer is { } answer ? answer(ctx) : Results.Json(new { redirectUri = (PublicUrl ?? Url) + "/outside/google/callback", expiresIn = 600 });
        });
        app.MapGet("/elsewhere", () => { Elsewhere++; return Results.Json(new { clientId = "other.example", clientSecret = "elsewhere-secret", version = 9 }); });
    }

    public async Task StopAsync()
    {
        if (_app is not null) { await _app.StopAsync(); await _app.DisposeAsync(); _app = null; }
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}
