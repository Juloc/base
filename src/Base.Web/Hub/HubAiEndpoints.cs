using Base.Accounts;
using Base.Core;
using Base.Web.Auth;

namespace Base.Web;

public sealed record HubConnectionDto(string? Url, bool KeySet, string? Host);
public sealed record HubConnectionRequest(string? Url, string? Key);
public sealed record AiModelsDto(AiModel[] Models);

/// <summary>
/// The card <i>Connections</i> (role admin) talks to these: the address of the hub's API and the app key, pasted by hand (contract stage 2). The key goes in and never
/// comes back. A person's own AI state is <c>GET /api/account/ai</c>; switching it on and the daily limit are ordinary settings (<c>ai.enabled</c>, <c>ai.daily_calls</c>).
/// </summary>
internal static class HubAiModule
{
    public const string Connection = "/api/hub-connection";

    private static Error Field(string field, string code, string message) => new(ErrorKind.Invalid, code, message, new Dictionary<string, string> { [field] = code });

    public static IServiceCollection AddBaseAi(this IServiceCollection services)
    {
        services.AddSingleton<HubKeyStore>();
        services.AddSingleton<PersonZone>(_ => (_, _) => Task.FromResult(TimeZoneInfo.Utc));     // an app with its people's zones registers its own after AddBase
        services.AddSingleton<HubAi>();
        return services;
    }

    public static void MapBaseAi(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/account/ai", async (HttpContext ctx, HubAi ai) => await ai.StateAsync(ctx.Person().UserId, ctx.RequestAborted));

        var admin = app.MapGroup(Connection).RequireRole(Roles.Admin);

        admin.MapGet("", async (HubKeyStore keys, CancellationToken ct) => Dto(await keys.GetAsync(ct)));

        admin.MapPut("", async (HubConnectionRequest body, HttpContext ctx, HubKeyStore keys, AuditStore audit) =>
        {
            var current = await keys.GetAsync(ctx.RequestAborted);
            if (HubKeyStore.NormalizeUrl(body.Url) is not { } url) return Field("url", "hub.url", "The address must be https (http only for this machine), without path.").ToHttp();
            string? key = string.IsNullOrEmpty(body.Key) ? null : body.Key.Trim();
            if (key is not null && !HubKeyStore.KeyOk(key)) return Field("key", "hub.key", "The key has 8 to 300 characters without spaces.").ToHttp();
            if (key is null && current.Key is null) return Field("key", "hub.key_missing", "The key of this app is missing.").ToHttp();
            await keys.SaveAsync(url, key, ctx.RequestAborted);
            await audit.AddAsync(ctx.Person().UserName, "hub.connection", ctx.ClientIp(), key is null ? "address" : "address and key", ctx.RequestAborted);
            return Results.NoContent();
        });

        admin.MapDelete("", async (HttpContext ctx, HubKeyStore keys, AuditStore audit) =>
        {
            await keys.ClearAsync(ctx.RequestAborted);
            await audit.AddAsync(ctx.Person().UserName, "hub.connection", ctx.ClientIp(), "removed", ctx.RequestAborted);
            return Results.NoContent();
        });

        // asks the hub which models this app may use: it shows that address and key work, and fills the choice of the level
        admin.MapPost("/check", async (HubAi ai, CancellationToken ct) => (await ai.ModelsAsync(ct)).ToHttp(models => Results.Ok(new AiModelsDto(models))));
    }

    public static HubConnectionDto Dto(HubConnection c) => new(c.Url, c.Key is not null, c.Host);
}
