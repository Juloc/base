using System.Net;
using System.Text;
using System.Text.Json;
using Base.Accounts;

namespace Base.Tests;

/// <summary>
/// Google's token and revoke doors as far as one shared client needs them (decision 892): a GRANT belongs to one client and one account, whoever holds a token of it, and a revoke of ANY of its tokens ends the whole grant. So a test sees whether
/// one app ended the access of another. It is the network of <c>OutsideHttp</c>; no stand-in is on, since the hub's client is never used next to one.
/// </summary>
internal sealed class TestGoogle : HttpMessageHandler
{
    private sealed record Code(string ClientId, string Account, string RedirectUri, string Challenge, string Scope);
    private sealed record Token(string ClientId, string Account, bool Refresh, string Scope);

    private readonly Dictionary<string, Code> _codes = [];
    private readonly Dictionary<string, Token> _tokens = [];
    private int _next;

    /// <summary>Every token a revoke was asked for. With one shared client an app should ask for none.</summary>
    public List<string> RevokeCalls { get; } = [];

    /// <summary>The <c>redirect_uri</c> of each code exchange, in order.</summary>
    public List<string> ExchangedRedirects { get; } = [];

    /// <summary>The scope the next grant carries; null: what was asked for.</summary>
    public string? GrantedScope { get; set; }

    /// <summary>While set, a revoke is answered with this status and nothing ends.</summary>
    public int? FailRevoke { get; set; }

    /// <summary>What happens while a refresh is being answered (something else in the app at the same moment).</summary>
    public Func<Task>? DuringRefresh { get; set; }

    /// <summary>The person approves at the address the app sent the browser to, for this account: the code Google sends back.</summary>
    public string Consent(Uri authorize, string account)
    {
        var q = System.Web.HttpUtility.ParseQueryString(authorize.Query);
        var code = "code-" + Interlocked.Increment(ref _next);
        lock (_tokens) _codes[code] = new(q["client_id"]!, account, q["redirect_uri"]!, q["code_challenge"]!, q["scope"]!);
        return code;
    }

    public string? AccountOf(string accessToken)
    {
        lock (_tokens) return _tokens.TryGetValue(accessToken, out var t) && !t.Refresh ? t.Account : null;
    }

    /// <summary>Whether any token of this client and account is still alive: the grant.</summary>
    public bool Alive(string clientId, string account)
    {
        lock (_tokens) return _tokens.Values.Any(t => t.ClientId == clientId && t.Account == account);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var form = System.Web.HttpUtility.ParseQueryString(request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct));
        if (form["grant_type"] == "refresh_token" && DuringRefresh is { } during) await during();
        lock (_tokens)
        {
            if (request.RequestUri!.AbsoluteUri.EndsWith("/revoke", StringComparison.Ordinal)) return Revoke(form["token"] ?? "");
            var client = form["client_id"] ?? "";
            if (form["grant_type"] == "refresh_token")
            {
                var held = form["refresh_token"] ?? "";
                return _tokens.TryGetValue(held, out var t) && t.Refresh && t.ClientId == client ? Issue(client, t.Account, t.Scope, withRefresh: false) : Json(HttpStatusCode.BadRequest, new { error = "invalid_grant" });
            }
            if (!_codes.Remove(form["code"] ?? "", out var c) || c.ClientId != client || c.RedirectUri != form["redirect_uri"] || ConnectRules.S256(form["code_verifier"] ?? "") != c.Challenge)
                return Json(HttpStatusCode.BadRequest, new { error = "invalid_grant" });
            ExchangedRedirects.Add(form["redirect_uri"]!);
            return Issue(client, c.Account, GrantedScope ?? c.Scope, withRefresh: true);
        }
    }

    private HttpResponseMessage Issue(string client, string account, string scope, bool withRefresh)
    {
        var access = "access-" + Interlocked.Increment(ref _next);
        _tokens[access] = new(client, account, false, scope);
        string? refresh = null;
        if (withRefresh) _tokens[refresh = "refresh-" + Interlocked.Increment(ref _next)] = new(client, account, true, scope);
        return Json(HttpStatusCode.OK, new { access_token = access, refresh_token = refresh, expires_in = 3600, token_type = "Bearer", scope });
    }

    private HttpResponseMessage Revoke(string token)
    {
        RevokeCalls.Add(token);
        if (FailRevoke is { } status) return Json((HttpStatusCode)status, new { error = "x" });
        if (!_tokens.TryGetValue(token, out var t)) return Json(HttpStatusCode.BadRequest, new { error = "invalid_token" });
        foreach (var k in _tokens.Where(x => x.Value.ClientId == t.ClientId && x.Value.Account == t.Account).Select(x => x.Key).ToArray()) _tokens.Remove(k);
        return Json(HttpStatusCode.OK, new { });
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object body) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
}
