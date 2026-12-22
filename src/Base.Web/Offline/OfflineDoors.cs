using System.Globalization;
using System.Text.Json;
using Base.Core;
using Base.Service;
using Base.Ui;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Web;

/// <summary>The address of an offline set: <c>GET</c> reads the rows, <c>POST</c> sends actions.</summary>
public static class OfflinePaths
{
    public const string Prefix = "/api/offline/";

    public static string Of(string set) => Prefix + set;

    /// <summary>The header with the random id of the device.</summary>
    public const string DeviceHeader = "X-Base-Device";
}

/// <summary>
/// The two JSON addresses of each offline set (decision 908). Both need the session cookie and the header <c>X-Base: 1</c>; sending also needs the Origin of this host AND the session's form token, which the read hands out and the
/// device never stores (SEC-04). <c>410</c> is the one signal on which a device deletes what it kept: the person may no longer read the set (<c>scope: set</c>) or is blocked or deleted (<c>scope: all</c>).
/// </summary>
internal static class OfflineDoors
{
    // 100 actions with the longest row, version, mark and input, every character of them escaped, are about 430 KB
    public const int MostActions = 100, MaxBody = 512 * 1024;

    private sealed record Send(string? Token, Guid Person, IReadOnlyList<OfflineEnvelope?>? Actions);

    public static void MapOfflineDoors(this IEndpointRouteBuilder app, OfflineRegistry registry)
    {
        foreach (var entry in registry.Sets)
        {
            app.MapGet(OfflinePaths.Of(entry.Set.Name), ctx => ReadAsync(ctx, entry)).ExcludeFromDescription();
            app.MapPost(OfflinePaths.Of(entry.Set.Name), ctx => SendAsync(ctx, entry)).ExcludeFromDescription();
        }
    }

    private static async Task ReadAsync(HttpContext ctx, OfflineEntry entry)
    {
        var ct = ctx.RequestAborted;
        var (scope, device) = Begin(ctx);
        if (ctx.Request.Headers[RequestChecks.Header] != "1" || !RequestChecks.FetchSiteOk(ctx.Request)) { await Refused(ctx); return; }
        if (await CallerAsync(ctx, scope, entry, device) is not { } caller) return;
        var sets = ctx.RequestServices.GetRequiredService<OfflineSets>();
        var rows = await sets.RowsAsync(entry, ct);
        if (!rows.Ok) { await FailedRead(ctx, rows.Error!); return; }
        if (device != Guid.Empty) await ctx.RequestServices.GetRequiredService<OfflineStore>().SeenAsync(caller.UserId, device, ct);
        var lang = ctx.RequestServices.GetRequiredService<TextCatalog>().For(caller.Language, ctx.Request.Headers.AcceptLanguage).Language;
        await Json(ctx, 200, new { set = entry.Set.Name, person = caller.UserId, token = caller.FormToken, lang, days = entry.Set.Days, rows = rows.Value });
    }

    private static async Task SendAsync(HttpContext ctx, OfflineEntry entry)
    {
        var ct = ctx.RequestAborted;
        var request = ctx.Request;
        var (scope, device) = Begin(ctx);
        // SEC-04: the app's own page (a header a foreign page cannot send without a preflight, and an Origin of this host), then the session and, in the body, its form token
        if (request.Headers[RequestChecks.Header] != "1" || !RequestChecks.SameOrigin(request) || !RequestChecks.FetchSiteOk(request)) { await Refused(ctx); return; }
        if (request.ContentLength > MaxBody) { await Fail(ctx, 413, "too_large"); return; }
        if (await CallerAsync(ctx, scope, entry, device) is not { } caller) return;

        Send? body;
        try
        {
            if (ctx.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = MaxBody;
            request.Body = new LimitedBody(request.Body, MaxBody);
            body = await JsonSerializer.DeserializeAsync<Send>(request.Body, ServiceEndpoints.Json, ct);
        }
        catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge) { await Fail(ctx, 413, "too_large"); return; }
        catch (Exception e) when (e is JsonException or BadHttpRequestException or NotSupportedException) { await Fail(ctx, 400, "invalid"); return; }
        if (body is null || !RequestChecks.TokenEquals(body.Token ?? "", caller.FormToken)) { await Refused(ctx); return; }
        if (body.Person != caller.UserId) { await Fail(ctx, 409, "offline.other_person"); return; }
        if (body.Actions is not { Count: > 0 and <= MostActions } actions || actions.Any(a => a is null)) { await Fail(ctx, 400, "invalid"); return; }

        var sets = ctx.RequestServices.GetRequiredService<OfflineSets>();
        var rows = await sets.RowsAsync(entry, ct);
        if (!rows.Ok) { await FailedRead(ctx, rows.Error!); return; }
        var (replies, stop) = await sets.ApplyAsync(entry, device, actions!, rows.Value, request.Headers.AcceptLanguage, ct);
        // what ran is answered even when the batch stopped, so the device does not wait for it; only a batch that ran nothing says why it stopped
        if (stop is not null && replies.Count == 0)
        {
            if (stop.RetryAfter > 0) ctx.Response.Headers.RetryAfter = stop.RetryAfter.ToString(CultureInfo.InvariantCulture);
            await Fail(ctx, stop.Status, stop.Code);
            return;
        }
        await Json(ctx, 200, new { answers = replies });
    }

    private static (RequestScope Scope, Guid Device) Begin(HttpContext ctx)
    {
        Base.Service.SecurityHeaders.Apply(ctx);
        ctx.Response.Headers.CacheControl = "no-store";
        var scope = ctx.RequestServices.GetRequiredService<RequestScope>();
        scope.Enter();
        var app = ctx.RequestServices.GetRequiredService<AppId>();
        var client = ctx.RequestServices.GetService<IClientReader>()?.Read(ctx) ?? new ClientInfo(ctx.Connection.RemoteIpAddress?.ToString() ?? "?", ctx.Request.Headers.UserAgent.ToString(), ClientInfo.Plain(ctx.Connection.RemoteIpAddress), Host: ClientInfo.HostOf(ctx.Request));
        scope.SetClient(client with { Device = DeviceMark.Read(ctx.Request, app) });
        return (scope, Guid.TryParse(ctx.Request.Headers[OfflinePaths.DeviceHeader].ToString(), out var device) ? device : Guid.Empty);
    }

    /// <summary>The person of the session who may read the set, else null and the answer is written.</summary>
    private static async Task<Caller?> CallerAsync(HttpContext ctx, RequestScope scope, OfflineEntry entry, Guid device)
    {
        var app = ctx.RequestServices.GetRequiredService<AppId>();
        var read = Cookies.ReadSession(app, ctx.Request);
        var caller = await scope.ResolveCallerAsync(read.Value, ctx.RequestAborted);
        if (scope.NewSessionToken is { } fresh) Cookies.WriteSession(ctx.Response, ctx.Request, app, fresh, read.Framed);
        if (caller is null)
        {
            if (device != Guid.Empty && await ctx.RequestServices.GetRequiredService<OfflineStore>().GoneAsync(device, ctx.RequestAborted)) await Gone(ctx, "all");
            else await Fail(ctx, 401, "unauthorized");
            return null;
        }
        if (!scope.Allows(entry.Read.Info.Permission)) { await Gone(ctx, "set"); return null; }
        return caller;
    }

    private static Task FailedRead(HttpContext ctx, Error error) =>
        error.Kind is ErrorKind.Forbidden or ErrorKind.NotFound ? Gone(ctx, "set") : Fail(ctx, error.Status, error.Code);

    private static Task Gone(HttpContext ctx, string scope) => Json(ctx, 410, new { error = "offline.gone", scope });

    private static Task Refused(HttpContext ctx) => Fail(ctx, 403, "request.refused");

    private static Task Fail(HttpContext ctx, int status, string code) => Json(ctx, status, new { error = code });

    private static Task Json<T>(HttpContext ctx, int status, T value)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        return JsonSerializer.SerializeAsync(ctx.Response.Body, value, ServiceEndpoints.Json, ctx.RequestAborted);
    }
}
