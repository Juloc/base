using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Base.Accounts;
using Base.Core;
using Base.Service;
using Base.Ui;

namespace Base.Web;

/// <summary>One folder level of Google Drive as the dialog shows it: the folders to step into, the files to tick (type and size as Drive says, the size 0 for a Google document that has none), and the cursor of the next page.</summary>
internal sealed record DriveListing(IReadOnlyList<DriveFolder> Folders, IReadOnlyList<DriveFile> Files, string? Next);

internal sealed record DriveFolder(string Id, string Name);

internal sealed record DriveFile(string Id, string Name, long Size, string Type, string? Modified);

/// <summary>Why a call to Drive did not give what was asked: the token is not good any more (the person connects again), or the call failed (not found, not allowed, too large, no answer).</summary>
internal enum DriveFailure { None, Rejected, Gone, TooLarge, Failed }

/// <summary>
/// The server side of Google Drive (decision 879, scope <c>drive.readonly</c> only): the listing of a folder and the bytes of a file, with the person's access token (<see cref="OutsideTokens"/>), never any script of Google in the browser. The
/// token goes to <c>www.googleapis.com</c> only; no redirect is followed. Every id that goes into an address or a query is checked first (a Drive id is letters, digits, dash and underscore; <c>root</c> is the person's own top). A Google document, sheet or
/// slide has no bytes of its own: it is exported as a PDF. Nothing of what Drive answers is kept.
/// </summary>
internal sealed partial class DriveClient : IDisposable
{
    public const string Api = "https://www.googleapis.com/drive/v3/files";
    public const string FolderType = "application/vnd.google-apps.folder";
    private const string AppsPrefix = "application/vnd.google-apps.";
    private const int PageSize = 100, MaxAnswerBytes = 512 * 1024;

    [GeneratedRegex("^[A-Za-z0-9_-]{1,128}$", RegexOptions.None, matchTimeoutMilliseconds: 200)]
    private static partial Regex IdShape();

    private readonly HttpClient _http;

    public DriveClient() : this(new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { }

    /// <summary>For a test: another handler in place of the network.</summary>
    internal DriveClient(HttpMessageHandler handler) => _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };

    public TimeSpan HeadLimit { get; set; } = TimeSpan.FromSeconds(30);

    public void Dispose() => _http.Dispose();

    /// <summary>Whether a value may be a folder or file id of Drive (the person's top is <c>root</c>).</summary>
    public static bool IdOk(string? id) => id is not null && IdShape().IsMatch(id);

    /// <summary>Whether a cursor of Drive's pages may be passed on: a plain token, at most 2000 characters.</summary>
    public static bool CursorOk(string? cursor) => cursor is { Length: > 0 and <= 2000 } && cursor.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '=' or '.' or '~' or '+' or '/');

    private static HttpRequestMessage Get(string url, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json");
        return request;
    }

    private static DriveFailure Failure(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => DriveFailure.Rejected,
        HttpStatusCode.NotFound => DriveFailure.Gone,
        HttpStatusCode.RequestEntityTooLarge => DriveFailure.TooLarge,
        _ => DriveFailure.Failed,                // 403 is a file the person may not read, or the limits of the API: not the token
    };

    private static async Task<JsonDocument?> ReadJsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength > MaxAnswerBytes) return null;
        await using var s = await response.Content.ReadAsStreamAsync(ct);
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int n;
        while ((n = await s.ReadAsync(buffer, ct)) > 0) { ms.Write(buffer, 0, n); if (ms.Length > MaxAnswerBytes) return null; }
        try { return JsonDocument.Parse(ms.ToArray()); } catch (JsonException) { return null; }
    }

    /// <summary>
    /// The folder <paramref name="folder"/> (<c>root</c> or an id), folders first and each by name, one page of at most 100 entries; <paramref name="cursor"/> is the <c>next</c> of the page before. Shortcuts are left out (they would name a file the
    /// person did not choose here); a trashed entry is never listed.
    /// </summary>
    public async Task<(DriveFailure Failure, DriveListing? Listing)> ListAsync(string token, string folder, string? cursor, CancellationToken ct)
    {
        if (!IdOk(folder) || (cursor is not null && !CursorOk(cursor))) return (DriveFailure.Failed, null);
        var query = $"'{folder}' in parents and trashed = false and mimeType != 'application/vnd.google-apps.shortcut'";
        var url = Api + "?pageSize=" + PageSize + "&orderBy=" + Uri.EscapeDataString("folder,name") + "&q=" + Uri.EscapeDataString(query)
            + "&fields=" + Uri.EscapeDataString("nextPageToken,files(id,name,mimeType,size,modifiedTime)") + (cursor is null ? "" : "&pageToken=" + Uri.EscapeDataString(cursor));
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(HeadLimit);
            using var request = Get(url, token);
            using var response = await _http.SendAsync(request, limit.Token);
            if (!response.IsSuccessStatusCode) return (Failure(response.StatusCode), null);
            using var doc = await ReadJsonAsync(response, limit.Token);
            if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Object) return (DriveFailure.Failed, null);
            var folders = new List<DriveFolder>();
            var files = new List<DriveFile>();
            if (doc.RootElement.TryGetProperty("files", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var item in list.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object || Text(item, "id") is not { } id || !IdOk(id) || Text(item, "name") is not { } name || Text(item, "mimeType") is not { } type) continue;
                    name = name.Length > 255 ? name[..255] : name;
                    if (type == FolderType) folders.Add(new DriveFolder(id, name));
                    else files.Add(new DriveFile(id, name, Size(item), type.Length > 100 ? "" : type, Text(item, "modifiedTime") is { Length: <= 40 } m ? m : null));
                }
            var next = Text(doc.RootElement, "nextPageToken") is { } t && CursorOk(t) ? t : null;
            return (DriveFailure.None, new DriveListing(folders, files, next));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException && !ct.IsCancellationRequested) { return (DriveFailure.Failed, null); }
    }

    private static string? Text(JsonElement o, string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static long Size(JsonElement o) => o.TryGetProperty("size", out var v) && v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;

    /// <summary>
    /// The bytes of one file: its name and type first (one small call), then <c>alt=media</c>; a Google document, sheet or slide is exported as a PDF (<c>.pdf</c> is added to the name). A file larger than <paramref name="maxBytes"/> by its own size is refused
    /// before a byte is read, one that does not say its size is cut by the intake. The answer is closed with the <see cref="PickOpened"/>.
    /// </summary>
    public async Task<(DriveFailure Failure, PickOpened? Opened)> OpenAsync(string token, string id, long maxBytes, CancellationToken ct)
    {
        if (!IdOk(id) || id == "root") return (DriveFailure.Failed, null);
        HttpResponseMessage? media = null;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(HeadLimit);
            string name, type;
            long size;
            using (var request = Get(Api + "/" + id + "?fields=" + Uri.EscapeDataString("id,name,mimeType,size"), token))
            using (var response = await _http.SendAsync(request, limit.Token))
            {
                if (!response.IsSuccessStatusCode) return (Failure(response.StatusCode), null);
                using var doc = await ReadJsonAsync(response, limit.Token);
                if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Object) return (DriveFailure.Failed, null);
                (name, type, size) = (Text(doc.RootElement, "name") ?? "file", Text(doc.RootElement, "mimeType") ?? "", Size(doc.RootElement));
            }
            if (type == FolderType) return (DriveFailure.Failed, null);
            var google = type.StartsWith(AppsPrefix, StringComparison.Ordinal);
            if (!google && size > maxBytes) return (DriveFailure.TooLarge, null);
            var url = google ? Api + "/" + id + "/export?mimeType=" + Uri.EscapeDataString("application/pdf") : Api + "/" + id + "?alt=media";
            if (google && !name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) name += ".pdf";
            using var get = Get(url, token);
            get.Headers.Accept.Clear();
            media = await _http.SendAsync(get, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (!media.IsSuccessStatusCode) { var why = Failure(media.StatusCode); media.Dispose(); return (why, null); }
            if (media.Content.Headers.ContentLength > maxBytes) { media.Dispose(); return (DriveFailure.TooLarge, null); }
            var stream = await media.Content.ReadAsStreamAsync(ct);
            var opened = new PickOpened(stream, name, google ? "application/pdf" : type, media);
            media = null;
            return (DriveFailure.None, opened);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException && !ct.IsCancellationRequested) { return (DriveFailure.Failed, null); }
        finally { media?.Dispose(); }
    }
}

/// <summary>The source "Google Drive" of the dialog (<c>drive:{id}</c>): the file is downloaded (or exported) with the access token of the person who posts the form, and goes through the intake like every source.</summary>
internal sealed class DrivePickSource(OutsideTokens tokens, DriveClient drive) : IPickSource
{
    public string Kind => "drive";

    public async Task<Result<PickOpened>> OpenAsync(string id, Caller caller, long maxBytes, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            string? token;
            try { token = await tokens.AccessTokenAsync(caller.UserId, FilePick.DriveProvider, ct); }
            catch (OutsideException) { return Error.Invalid("pick_unavailable", "Google Drive could not be asked."); }
            if (token is null) return Error.Invalid("pick_unavailable", "Google Drive is not connected.");
            var (failure, opened) = await drive.OpenAsync(token, id, maxBytes, ct);
            if (failure == DriveFailure.None) return opened!;
            if (failure == DriveFailure.Rejected && attempt == 0 && await tokens.RejectedAsync(caller.UserId, FilePick.DriveProvider, token, ct) == OutsideRejection.Retry) continue;
            return Error.Invalid(failure switch { DriveFailure.Rejected => "pick_unavailable", DriveFailure.Gone => "pick_gone", DriveFailure.TooLarge => "pick_too_large", _ => "pick_failed" }, "The file could not be taken from Google Drive.");
        }
        return Error.Invalid("pick_failed", "The file could not be taken from Google Drive.");
    }
}
