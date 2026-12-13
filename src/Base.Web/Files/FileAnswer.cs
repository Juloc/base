using Base.Accounts;
using Base.Core;
using Base.Service;
using Microsoft.Net.Http.Headers;

namespace Base.Web.Files;

/// <summary>
/// The answer of a raw door of the app that is a file behind the session (decision 586): a picture, a drawing, an export. Every answer is written the same strict way, whatever the door: <c>Cache-Control: no-store</c>,
/// <c>X-Content-Type-Options: nosniff</c>, a <c>Content-Disposition</c> (a name given: <c>attachment</c> with the name encoded as RFC 6266 asks, <c>filename*</c> for a name that is not plain ASCII; no name: <c>inline</c>) and a content policy that
/// allows nothing: <c>sandbox; default-src 'none'</c>. A drawing or a page that a browser would RUN (<c>image/svg+xml</c>, <c>text/html</c>) is therefore never shown inline except inside that sandbox; the one exception is an inline PDF, which the browser's own
/// viewer cannot draw inside a sandbox (its policy is <c>default-src 'none'</c> alone). A stream is copied in small pieces and never held whole in memory.
/// <para>
/// The permission is checked BEFORE any byte: a door maps <c>GET</c> with <see cref="GuardedAsync"/>, which asks for the session and the permission first and only then lets the app's code look the file up and make the answer (SEC-03). The door is declared in
/// <see cref="BaseAppOptions.RawDoors"/> with <see cref="DoorProof.Session"/>. A page answers a file with <c>PageContext.File</c> (a GET) or <c>PageResult.File</c> (a post); its own guard is the page's. A service answers JSON.
/// </para>
/// </summary>
public sealed class FileAnswer : Base.Ui.IFileAnswer
{
    private readonly byte[]? _bytes;
    private readonly Stream? _stream;
    private readonly long? _length;
    private readonly string _type;
    private readonly string? _name;

    private FileAnswer(byte[]? bytes, Stream? stream, long? length, string contentType, string? downloadName)
    {
        if (!ValidType(contentType)) throw new ArgumentException("The content type is of the form type/subtype (letters, digits and . + -), without parameters.", nameof(contentType));
        _bytes = bytes;
        _stream = stream;
        _length = length;
        _type = contentType.ToLowerInvariant();
        _name = downloadName is null ? null : FileNames.Clean(downloadName);
    }

    /// <summary>An answer of bytes the app holds. With a <paramref name="downloadName"/> it is a download of that name, without one it is shown inline (a drawing or a page only inside the sandbox, see the type).</summary>
    public static FileAnswer Bytes(byte[] data, string contentType, string? downloadName = null) =>
        new(data ?? throw new ArgumentNullException(nameof(data)), null, data.LongLength, contentType, downloadName);

    /// <summary>
    /// An answer read from <paramref name="stream"/> and copied to the person in small pieces (a file, an export that is made while it is sent); the answer closes the stream when it is done, and also when the person goes away. <paramref name="length"/> is the number of
    /// bytes when the app knows it (it is then the <c>Content-Length</c>; a seekable stream tells it itself), else the answer is sent in pieces of unknown size. A name makes it a download, as for <see cref="Bytes"/>.
    /// </summary>
    public static FileAnswer Stream(Stream stream, string contentType, string? downloadName = null, long? length = null) =>
        new(null, stream ?? throw new ArgumentNullException(nameof(stream)), length ?? (stream.CanSeek ? stream.Length - stream.Position : null), contentType, downloadName);

    /// <summary>What the app's code gets when the guard has let a person in: the request's scope (to call its services) and the person.</summary>
    public delegate Task<Result<FileAnswer>> Maker(RequestScope scope, Caller caller);

    /// <summary>
    /// The guarded door (SEC-03): <c>GET</c> and <c>HEAD</c> only (a 405 for any other method: a door that changes something checks the form token of SEC-04, and this is not that); the session first (401), then the <paramref name="permission"/> of the door (403,
    /// in memory), and only then <paramref name="make"/> runs, so nothing of the file is looked up, opened or read for a person who may not have it. What <paramref name="make"/> returns as an error (a file that is not there is <see cref="Error.NotFound"/>, one the
    /// person may not read is <see cref="Error.Forbidden"/>) is written as the app's error page and nothing of the file with it. The database connection of the request is given back before the first byte, so a long download holds none. The permission must be
    /// named: <see cref="Permissions.Session"/> for "any signed-in person", never an empty text.
    /// </summary>
    public static async Task<IResult> GuardedAsync(HttpContext ctx, string permission, Maker make)
    {
        if (string.IsNullOrWhiteSpace(permission)) throw new ArgumentException("A door names its permission.", nameof(permission));
        var errors = FileDoors.Errors(ctx);
        ctx.Response.Headers.CacheControl = "no-store";
        if (!HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method))
        {
            await errors.WriteAsync(ctx, StatusCodes.Status405MethodNotAllowed, 0, "This address only answers a read.");
            return Results.Empty;
        }
        if (await FileDoors.SessionAsync(ctx) is not { } session) return Results.Empty;
        var (scope, caller) = session;
        if (!scope.Allows(permission)) { await errors.WriteAsync(ctx, Error.Forbidden(), caller); return Results.Empty; }
        var made = await make(scope, caller);
        if (!made.Ok) { await errors.WriteAsync(ctx, made.Error!, caller); return Results.Empty; }
        await scope.Sql.ReleaseAsync();
        return made.Value;
    }

    private const int Piece = 64 * 1024;

    public async Task ExecuteAsync(HttpContext ctx)
    {
        var stream = _stream;
        try
        {
            var headers = ctx.Response.Headers;
            if (_name is { } name)
            {
                var disposition = new ContentDispositionHeaderValue("attachment");
                disposition.SetHttpFileName(name);
                headers.ContentDisposition = disposition.ToString();
            }
            else headers.ContentDisposition = "inline";
            headers.CacheControl = "no-store";
            headers["X-Content-Type-Options"] = "nosniff";
            // a PDF shown inline is drawn by the browser's own viewer, which a sandbox stops; everything else, a drawing or a page above all, is sandboxed with no source at all
            headers.ContentSecurityPolicy = _name is null && _type == "application/pdf" ? "default-src 'none'" : "sandbox; default-src 'none'";
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            ctx.Response.ContentType = _type.StartsWith("text/", StringComparison.Ordinal) ? _type + "; charset=utf-8" : _type;
            if (_length is { } length) ctx.Response.ContentLength = length;
            if (HttpMethods.IsHead(ctx.Request.Method)) return;
            if (_bytes is { } bytes) { await ctx.Response.Body.WriteAsync(bytes, ctx.RequestAborted); return; }
            var buffer = new byte[Piece];
            int read;
            while ((read = await stream!.ReadAsync(buffer, ctx.RequestAborted)) > 0) await ctx.Response.Body.WriteAsync(buffer.AsMemory(0, read), ctx.RequestAborted);
        }
        finally
        {
            if (stream is not null) await stream.DisposeAsync();
        }
    }

    private static bool ValidType(string type)
    {
        if (string.IsNullOrEmpty(type) || type.Length > 100) return false;
        var slash = type.IndexOf('/');
        return slash > 0 && slash < type.Length - 1 && type.IndexOf('/', slash + 1) < 0 && type.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '+' or '-');
    }
}
