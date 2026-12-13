using Base.Core;
using Base.Service;
using Base.Ui;
using Microsoft.Extensions.Primitives;

namespace Base.Web.Files;

/// <summary>
/// The doors of the files an app reaches by path (decisions 686 and 687), none of them a page and each listed in <c>RawDoors.PathFiles</c> with its proof (SEC-03):
/// <list type="bullet">
/// <item><c>GET /paths/thumb?place=&amp;path=</c> (session, FILE-08): the thumbnail of a picture, only with <see cref="PathFilesOptions.Thumbs"/>.</item>
/// <item><c>GET /s/{token}/file</c> (the token of a link, FILE-07): the bytes of a share link, only with <see cref="PathFilesOptions.Share"/>.</item>
/// </list>
/// </summary>
internal static class PathDoors
{
    public static void MapPathDoors(this IEndpointRouteBuilder app, PathFilesOptions options)
    {
        if (options.Thumbs) app.MapGet(PathFilePaths.ThumbRoute, ctx => ThumbAsync(ctx)).ExcludeFromDescription();
        if (options.Share) app.MapGet(PathFilePaths.ShareFilePattern, ctx => ShareFileAsync(ctx)).ExcludeFromDescription();
    }

    /// <summary>
    /// The thumbnail of a picture (FILE-08): the session, then <see cref="PathThumbs.AskAsync"/> holds every rule. The answer is WebP with <c>nosniff</c>, a policy that allows nothing in a sandbox, <c>Cross-Origin-Resource-Policy: same-origin</c>, <c>Cache-Control: private, max-age=86400</c> and a tag
    /// (a browser that has the current one gets 304 before the file is opened); <c>Vary: Cookie</c> keeps another person who signs in on the same browser from being handed the picture of the person before. Everything that is no thumbnail is the one 404, except a wait (429).
    /// </summary>
    private static async Task ThumbAsync(HttpContext ctx)
    {
        var thumbs = ctx.RequestServices.GetRequiredService<PathThumbs>();
        ctx.Response.Headers.CacheControl = "no-store";
        if (await FileDoors.SessionAsync(ctx) is not { } session) return;
        var (scope, caller) = session;
        await scope.Sql.ReleaseAsync();                         // the work below must not hold the request's connection
        var answer = await thumbs.AskAsync(caller.UserId, Once(ctx.Request.Query["place"]), Once(ctx.Request.Query["path"]), ctx.Request.Headers.IfNoneMatch.ToString() is { Length: > 0 } sent ? sent : null, ctx.RequestAborted);
        if (answer.Error is { } error) { await FileDoors.Errors(ctx).WriteAsync(ctx, error, caller); return; }
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h.ContentSecurityPolicy = "default-src 'none'; sandbox";
        h["Cross-Origin-Resource-Policy"] = "same-origin";
        h.CacheControl = "private, max-age=86400";
        h.Vary = "Cookie";
        h.ETag = answer.Etag;
        if (answer.File is not { } path) { ctx.Response.StatusCode = StatusCodes.Status304NotModified; return; }
        FileStream stream;
        try { stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            h.Remove("ETag");
            h.CacheControl = "no-store";
            await FileDoors.Errors(ctx).WriteAsync(ctx, Error.NotFound(), caller);
            return;
        }
        await using (stream)
        {
            ctx.Response.ContentType = "image/webp";
            ctx.Response.ContentLength = stream.Length;
            await stream.CopyToAsync(ctx.Response.Body, ctx.RequestAborted);
        }
    }

    /// <summary>
    /// The bytes of a share link for a person without an account (FILE-07, FILE-04): the token is the only proof; every refusal is the base's 404 (a guesser who misses too often gets a 429); <see cref="OpenPathShare"/> holds every rule. The answer is an attachment of an unknown type
    /// with <c>nosniff</c> and a policy that allows nothing, in a sandbox; <c>?inline=1</c> shows a picture of the four types (by its bytes) and nothing else. Never cached, no referrer, same-origin resources only. The length is the one the opened stream has, and exactly that many bytes are sent.
    /// </summary>
    private static async Task ShareFileAsync(HttpContext ctx)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        var scope = ctx.RequestServices.GetRequiredService<RequestScope>();
        scope.Enter();
        scope.SetClient(ctx.RequestServices.GetRequiredService<IClientReader>().Read(ctx));
        var token = ctx.Request.RouteValues["token"]?.ToString();
        var inline = ctx.Request.Query["inline"].ToString() == "1";
        var result = await scope.Run(ctx.RequestServices.GetRequiredService<OpenPathShare>(), new PathShareOpen(token, inline), ctx.RequestAborted);
        if (!result.Ok) { await FileDoors.Errors(ctx).WriteAsync(ctx, result.Error!); return; }
        await using var file = result.Value;
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["Referrer-Policy"] = "no-referrer";
        h["Cross-Origin-Resource-Policy"] = "same-origin";
        h.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; sandbox; frame-ancestors 'none'";
        var disposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue(file.InlineType is null ? "attachment" : "inline");
        disposition.SetHttpFileName(FileNames.Clean(file.Name));
        h.ContentDisposition = disposition.ToString();
        ctx.Response.ContentType = file.InlineType ?? FileKinds.Binary;
        ctx.Response.ContentLength = file.Length;
        // the first bytes were read to see what the file is: they go first, then the rest, and not one byte more than the length that was announced
        var ct = ctx.RequestAborted;
        var sent = Math.Min(file.Head.Length, file.Length);
        await ctx.Response.Body.WriteAsync(file.Head.AsMemory(0, (int)sent), ct);
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            while (sent < file.Length)
            {
                var read = await file.Stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, file.Length - sent)), ct);
                if (read == 0) { ctx.Abort(); return; }              // the file ended before the length it had: the answer is cut, never padded
                await ctx.Response.Body.WriteAsync(buffer.AsMemory(0, read), ct);
                sent += read;
            }
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
    }

    /// <summary>A value of the query that was given exactly once; null when it is missing or given more than once (nobody may hide a second value behind the first).</summary>
    private static string? Once(StringValues values) => values.Count == 1 ? values[0] : null;
}
