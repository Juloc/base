using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Base.Accounts;

/// <summary>
/// The pure rules of the connect protocol (CONTRACT-03): the checks of what an asking app proposes (one origin, https, no fragment, a state, a challenge), the canonical form of an address, the code, the key and the verifier (RFC 7636, S256).
/// No database, no network. Random values come from <see cref="RandomNumberGenerator"/> and hashes from <see cref="SHA256"/>, nothing of our own (CODE-03).
/// </summary>
public static partial class ConnectRules
{
    /// <summary>How long a code lives.</summary>
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromSeconds(60);

    /// <summary>How long the row of a code stays after it ran out, so that a second presentation is still recognised as a replay.</summary>
    public static readonly TimeSpan CodeRetention = TimeSpan.FromMinutes(10);

    public const string KeyPrefix = "cak_";

    [GeneratedRegex("^[A-Za-z0-9_-]{43}$", RegexOptions.None, matchTimeoutMilliseconds: 200)]
    private static partial Regex ChallengeShape();

    public static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>A one-time code: 256 random bits.</summary>
    public static string NewCode() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>A key of a connected app: 256 random bits with a prefix that says what it is. Shown to the app once, kept only as a hash.</summary>
    public static string NewKey() => KeyPrefix + Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>SHA-256 as hex, for codes and keys: they hold 256 bits of randomness, so a fast hash is enough.</summary>
    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string S256(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public static bool ChallengeOk(string? challenge) => challenge is not null && ChallengeShape().IsMatch(challenge);

    public static bool ScopeNameOk(string? name) => name is { Length: >= 1 and <= 40 } && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    public static bool TokenShape(string? s) => s is { Length: >= 22 and <= 128 } && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '~' or '-');

    /// <summary>The state: base64url or base64 is accepted (22 to 128 characters).</summary>
    public static bool StateShape(string? s) => s is { Length: >= 22 and <= 128 } && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '~' or '+' or '/' or '=' or '-');

    /// <summary>Does the verifier belong to the challenge (S256 only)? The shape is checked, the comparison runs in constant time.</summary>
    public static bool VerifierMatches(string? verifier, string challenge)
    {
        if (!TokenShape(verifier)) return false;
        var a = Encoding.ASCII.GetBytes(S256(verifier!));
        var b = Encoding.ASCII.GetBytes(challenge);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    private static bool IsLoopbackName(string host) => host is "localhost" or "127.0.0.1" or "[::1]" or "::1";

    /// <summary>
    /// What is wrong with an address something is sent to, or null: absolute, https (http only to localhost, 127.0.0.1 or ::1), no user and password, no fragment, no wildcard, no backslash, no white space or control character, at most 300 characters.
    /// </summary>
    public static string? UriProblem(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 300 || value.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\')) return "the address is missing, too long or holds a character that is not allowed.";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Host.Length == 0) return "not a valid address.";
        if (uri.Scheme is not ("https" or "http")) return "only https (or http to localhost).";
        if (uri.Scheme == "http" && !IsLoopbackName(uri.Host.ToLowerInvariant())) return "http only to localhost, else https.";
        if (uri.UserInfo.Length > 0) return "without user and password.";
        if (uri.Fragment.Length > 0 || value.Contains('#')) return "without a fragment (#).";
        if (value.Contains('*')) return "no wildcards.";
        return null;
    }

    /// <summary>
    /// scheme, host and port ("scheme://host:port") of a checked address, lower case, the default port left out, the host in punycode (<see cref="Uri.IdnHost"/>): a look-alike letter stands as <c>xn--…</c> and never equals the Latin one. Null when it is no absolute address.
    /// </summary>
    public static string? OriginOf(string? uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u) || u.Host.Length == 0) return null;
        var host = u.HostNameType == UriHostNameType.IPv6 ? "[" + u.IdnHost.Trim('[', ']') + "]" : u.IdnHost;
        return $"{u.Scheme}://{host}{(u.IsDefaultPort ? "" : ":" + u.Port)}".ToLowerInvariant();
    }

    /// <summary>
    /// The one form of a checked return address that is shown, stored, compared and gone to: the origin of <see cref="OriginOf"/> and the path and query as the parser understood them. Never the string the request carried, so a trick of spelling
    /// (a backslash, an encoded host) cannot make what is shown differ from where the browser goes.
    /// </summary>
    public static string? Canonical(string? uri) => Uri.TryCreate(uri, UriKind.Absolute, out var u) && OriginOf(uri) is { } origin ? origin + u.PathAndQuery : null;

    /// <summary>Path and query of a canonical return address (shown under the origin).</summary>
    public static string ReturnPath(string canonical) => Uri.TryCreate(canonical, UriKind.Absolute, out var u) ? u.PathAndQuery : "";

    public static string? NameProblem(string? name) => string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60 || name.Any(char.IsControl) ? "app: 1 to 60 characters, no control character." : null;

    /// <summary>Appends fields to an address (an existing query stays); the values are encoded and a missing value is left out.</summary>
    public static string WithQuery(string uri, params (string Key, string? Value)[] fields)
    {
        var sb = new StringBuilder(uri);
        sb.Append(uri.Contains('?') ? '&' : '?');
        var first = true;
        foreach (var (k, v) in fields)
        {
            if (v is null) continue;
            if (!first) sb.Append('&');
            first = false;
            sb.Append(Uri.EscapeDataString(k)).Append('=').Append(Uri.EscapeDataString(v));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Checks what the app proposes; the request, or a short text (English, for the error page of the granter, never a redirect). Nothing is fetched. <c>want</c>: at least one scope the app declared; unknown ones are passed over, so a granter and an asker
    /// may know different scopes.
    /// </summary>
    public static (ConnectRequest? Request, string? Error) Check(string? app, string? ret, string? want, string? state, string? challenge, string? challengeMethod, IReadOnlyList<ConnectScope> declared)
    {
        var name = string.IsNullOrWhiteSpace(app) ? null : app.Trim();
        if (name is not null && NameProblem(name) is { } np) return (null, np);
        if (ret is null) return (null, "return is missing.");
        if (UriProblem(ret) is { } rp) return (null, "return: " + rp);
        if (!StateShape(state)) return (null, "state: 22 to 128 characters (A-Z a-z 0-9 . _ ~ + / = -).");
        if (!ChallengeOk(challenge)) return (null, "code_challenge: missing or not an S256 challenge (43 characters, base64url).");
        if (challengeMethod != "S256") return (null, "code_challenge_method: S256 only.");
        var known = declared.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        var wanted = (want ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(known.Contains).Distinct(StringComparer.Ordinal).ToArray();
        if (wanted.Length == 0) return (null, "want: at least one of " + string.Join(", ", known) + " is required.");
        return (new ConnectRequest(name, Canonical(ret)!, OriginOf(ret)!, state!, challenge!, wanted), null);
    }
}
