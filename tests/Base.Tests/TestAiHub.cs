using System.Text.Json;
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
/// A small AI gateway of a hub for the tests (<c>POST /api/ai/v1/chat</c>, <c>GET /api/ai/v1/models</c>), shaped as the JulOS chief described it:
/// Bearer app key, <c>{ id, model, text, usage, budget }</c> or <c>{ error: { code, message, resetsAt? } }</c>. What it answers can be set per test; every call is kept.
/// </summary>
internal sealed class TestAiHub : IAsyncDisposable
{
    public const string Key = "test-app-key-0000-aaaa";
    /// <summary>What the hub writes into its error messages: it must never reach the person, the answer or the log.</summary>
    public const string HubMessage = "HUB-MESSAGE-NOT-FOR-PEOPLE";

    public sealed record Call(Dictionary<string, string> Headers, string Body)
    {
        public JsonElement Json => JsonDocument.Parse(Body).RootElement.Clone();
    }

    private WebApplication? _app;
    public string Url { get; private set; } = "";
    public List<Call> Chats { get; } = [];
    public int ModelCalls { get; private set; }

    /// <summary>The answer to a chat; null: the normal answer with <see cref="Text"/>.</summary>
    public Func<HttpContext, Task<IResult>>? Answer { get; set; }

    /// <summary>Another answer of <c>GET /api/ai/v1/models</c> (0.5.1): a refusal, or another body.</summary>
    public Func<HttpContext, IResult>? ModelsAnswer { get; set; }
    public string Text { get; set; } = "An answer of the AI.";

    /// <summary>The key this gateway accepts (<see cref="Key"/> unless a test starts a second one, such as the AI app at its own address, with another).</summary>
    public string AppKey { get; private init; } = Key;

    public static async Task<TestAiHub> StartAsync(string? appKey = null)
    {
        var hub = new TestAiHub { AppKey = appKey ?? Key };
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

    public static IResult Error(int status, string code, string? resetsAt = null, string? scope = null)
    {
        var error = new Dictionary<string, string> { ["code"] = code, ["message"] = HubMessage };
        if (resetsAt is not null) error["resetsAt"] = resetsAt;
        if (scope is not null) error["scope"] = scope;
        return Results.Json(new { error }, statusCode: status);
    }

    private bool KeyOk(HttpContext ctx) => ctx.Request.Headers.Authorization.ToString() == "Bearer " + AppKey;

    private void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ai/v1/chat", async (HttpContext ctx) =>
        {
            using var reader = new StreamReader(ctx.Request.Body);
            var body = await reader.ReadToEndAsync();
            lock (Chats) Chats.Add(new Call(ctx.Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase), body));
            if (!KeyOk(ctx)) return Error(401, "invalid_key");
            if (Answer is { } answer) return await answer(ctx);
            return Results.Json(new { id = "c1", model = "example/fast", text = Text, usage = new { input = 10, output = 5 }, budget = new { left = 100 } });
        });
        app.MapGet("/api/ai/v1/models", (HttpContext ctx) =>
        {
            ModelCalls++;
            if (!KeyOk(ctx)) return Error(401, "invalid_key");
            if (ModelsAnswer is { } other) return other(ctx);
            // the exact shape JulOS confirmed (0.5.1): provider and efforts per model (efforts may be empty), the default at the top (may be null), and the providers that are away
            return Results.Json(new
            {
                models = new object[]
                {
                    new { id = "example/fast", provider = "example", name = "Fast", efforts = new[] { "low", "medium" }, @default = true },
                    new { id = "example/deep", provider = "example", name = "Deep", efforts = new[] { "low", "medium", "high", "xhigh", "unknown" }, @default = false },
                    new { id = "local/small", provider = "local", name = "Small", efforts = Array.Empty<string>(), @default = false },
                    new { id = "not a model id", provider = "x", name = "Broken", efforts = Array.Empty<string>(), @default = false },
                },
                @default = "example/fast",
                unavailable = new[] { "other", "not a provider" },
            });
        });
    }

    /// <summary>The hub goes away (the port stays closed).</summary>
    public async Task StopAsync()
    {
        if (_app is not null) { await _app.StopAsync(); await _app.DisposeAsync(); _app = null; }
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}
