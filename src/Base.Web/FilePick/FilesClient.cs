using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Base.Accounts;
using Base.Core;
using Base.Service;

namespace Base.Web;

/// <summary>
/// The calls of this app to the Files app (decision 877, contract <c>dateien-pick-vertrag.md</c>), made like every call to another app of the family: the address and the key of the connection (CONTRACT-03), no redirect, no proxy,
/// never a link-local address (<see cref="HubDirectory.CreateHandler"/>), a time limit for the answer's head. The key goes only to the connection's own base address.
/// </summary>
internal sealed class FilesClient : IDisposable
{
    public const string RedeemPath = "/api/files/v1/pick/redeem";

    private readonly HttpClient _http;

    public FilesClient() : this(HubDirectory.CreateHandler()) { }

    /// <summary>For a test: another handler in place of the network.</summary>
    internal FilesClient(HttpMessageHandler handler) => _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>How long the answer's head may take (the bytes follow at their own pace under the caller's token).</summary>
    public TimeSpan HeadLimit { get; set; } = TimeSpan.FromSeconds(30);

    public void Dispose() => _http.Dispose();

    private static Error Wrong(string code) => Error.Invalid(code, "The file could not be taken from the Files app.");

    /// <summary>
    /// Redeems a ticket: <c>POST {files}/api/files/v1/pick/redeem</c> with the connect key as Bearer, <c>{ticket, sub}</c> as JSON and <c>X-Max-Bytes</c>. 200 is the bytes (a stream the caller reads and the answer is closed with it); 404 and 409 are
    /// a ticket that is gone or a file that changed (<c>pick_gone</c>), 413 a file over the limit (<c>pick_too_large</c>), 401 and 403 a connection that does not hold the right (<c>pick_unavailable</c>), anything else <c>pick_failed</c>.
    /// A body larger than <paramref name="maxBytes"/> is refused by its length when it says one and is cut by the intake when it does not.
    /// </summary>
    public async Task<Result<PickOpened>> RedeemAsync(AppConnection files, string ticket, string? sub, long maxBytes, CancellationToken ct)
    {
        if (!Uri.TryCreate(files.Base.TrimEnd('/') + RedeemPath, UriKind.Absolute, out var url)) return Wrong("pick_unavailable");
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(JsonSerializer.Serialize(new { ticket, sub }), Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", files.Key);
        request.Headers.TryAddWithoutValidation("X-Max-Bytes", maxBytes.ToString(System.Globalization.CultureInfo.InvariantCulture));
        HttpResponseMessage? response = null;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(HeadLimit);
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK: break;
                case HttpStatusCode.NotFound or HttpStatusCode.Conflict or HttpStatusCode.Gone: response.Dispose(); return Wrong("pick_gone");
                case HttpStatusCode.RequestEntityTooLarge: response.Dispose(); return Wrong("pick_too_large");
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden: response.Dispose(); return Wrong("pick_unavailable");
                default: response.Dispose(); return Wrong("pick_failed");
            }
            if (response.Content.Headers.ContentLength > maxBytes) { response.Dispose(); return Wrong("pick_too_large"); }
            var stream = await response.Content.ReadAsStreamAsync(ct);
            var name = NameOf(response);
            var opened = new PickOpened(stream, name, "", response);
            response = null;
            return opened;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException && !ct.IsCancellationRequested)
        {
            return Wrong("pick_unavailable");
        }
        finally { response?.Dispose(); }
    }

    /// <summary>The name in <c>X-File-Name</c> (RFC 5987: <c>UTF-8''</c> and percent-encoding; a plain value is taken as it is); the intake cleans it again. Empty when there is none.</summary>
    internal static string NameOf(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("X-File-Name", out var values) || values.FirstOrDefault() is not { Length: > 0 and <= 600 } raw) return "";
        const string Prefix = "UTF-8''";
        if (!raw.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return raw;
        try { return Uri.UnescapeDataString(raw[Prefix.Length..]); }
        catch (UriFormatException) { return ""; }
    }
}

/// <summary>The source "Files" of the dialog (<c>files:{ticket}</c>): the ticket is redeemed at the Files app as the person who posts the form, by the connection that holds <c>files.pick</c>.</summary>
internal sealed class FilesPickSource(FilePickLink link, Base.Accounts.HubPeople people, FilesClient client) : IPickSource
{
    public string Kind => "files";

    public async Task<Result<PickOpened>> OpenAsync(string ticket, Caller caller, long maxBytes, CancellationToken ct)
    {
        if (await link.ConnectionAsync(FilePickLink.PickScope, ct) is not { } files) return Error.Invalid("pick_unavailable", "This app is not connected to the Files app.");
        var sub = await people.SubOfAsync(caller.UserId, ct);
        return await client.RedeemAsync(files, ticket, sub, maxBytes, ct);
    }
}
