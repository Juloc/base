using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Base.Web;

/// <summary>
/// Which addresses count as the reverse proxy in front of the app. Only from them the server believes X-Forwarded-For, -Proto and -Host
/// (the real client address for lockouts, and whether the person arrived over HTTPS, which decides the cookie and its prefix <c>__Host-</c>).
/// The list is the instance setting <c>proxy.trusted</c> (changed in the app, effective at once) plus the environment variable <c>BASE_PROXY_TRUSTED</c> (comma-separated, read once at the start).
/// An entry is an address ("192.0.2.10"), a network ("192.0.2.0/24") or a host name such as the Docker service <c>caddy</c>: a name is resolved with <c>System.Net.Dns</c> when the list is applied and again
/// every 60 seconds in the background, never on the request path; a lookup that fails keeps the last good addresses and says so once.
/// With no entry at all only this machine (127.0.0.0/8 and ::1) is believed: no private network is trusted by default, so a device that reaches the port directly cannot fake its address.
/// Behind a proxy that is not on this machine, name it (<c>BASE_PROXY_TRUSTED=caddy</c> in the Compose file or the setting in Installation) and publish the port only to it.
/// </summary>
public sealed class ProxyTrust : IDisposable
{
    public const string SettingKey = "proxy.trusted";
    public const string EnvName = "BASE_PROXY_TRUSTED";

    /// <summary>How often the host names are looked up again in the background.</summary>
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(60);

    private static readonly IPNetwork[] Loopback = [IPNetwork.Parse("127.0.0.0/8"), IPNetwork.Parse("::1/128")];

    private static readonly IPNetwork[] PrivateNetworks =
    [
        IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("172.16.0.0/12"), IPNetwork.Parse("192.168.0.0/16"), IPNetwork.Parse("fc00::/7"),
    ];

    private static readonly Regex HostName = new("^[A-Za-z0-9]([A-Za-z0-9_.-]*[A-Za-z0-9])?$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private readonly string[] _env;
    private readonly Func<string, IPAddress[]> _resolve;
    private readonly ILogger? _log;
    private readonly object _gate = new();
    private readonly Dictionary<string, IPNetwork[]> _good = new(StringComparer.OrdinalIgnoreCase);       // a name -> the addresses of its last good lookup
    private readonly HashSet<string> _failing = new(StringComparer.OrdinalIgnoreCase);                      // the names whose failed lookup was said
    private string[] _fromSetting = [];
    private Timer? _timer;
    private volatile IPNetwork[] _networks = Loopback;
    private volatile bool _unset = true;
    private volatile bool _ignoredSeen;
    private int _warned;

    /// <param name="env">The value of <c>BASE_PROXY_TRUSTED</c> (comma-separated), null when it is not set.</param>
    /// <param name="log">Where the one warning of a failed lookup and the one of the unset case go.</param>
    /// <param name="resolve">The lookup of a host name (a test puts in its own); the default is <c>System.Net.Dns</c> with a limit of 3 seconds.</param>
    public ProxyTrust(string? env = null, ILogger? log = null, Func<string, IPAddress[]>? resolve = null)
    {
        _log = log;
        _resolve = resolve ?? Lookup;
        var entries = new List<string>();
        foreach (var part in (env ?? "").Split([',', ' ', ';', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (IsEntry(part)) entries.Add(part);
            else _log?.LogWarning("An entry of {Name} is neither an address, a network nor a host name and is ignored.", EnvName);
        }
        _env = [.. entries];
        Rebuild();
    }

    /// <summary>True while neither the setting nor the environment variable names anything: only this machine is believed.</summary>
    public bool Unset => _unset;

    /// <summary>True once a request from a private address (not this machine) came with forwarded headers while nothing was set: they were ignored. The Installation page tells the administrator.</summary>
    public bool IgnoredForwardedSeen => _unset && _ignoredSeen;

    /// <summary>Takes over the stored setting (a JSON list of addresses, networks or host names); null or an empty list means "not set". The environment variable stays in the list.</summary>
    public void Apply(string? json)
    {
        var list = new List<string>();
        if (json is not null)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    foreach (var e in doc.RootElement.EnumerateArray())
                        if (e.ValueKind == JsonValueKind.String && e.GetString()?.Trim() is { } s && IsEntry(s)) list.Add(s);
            }
            catch (JsonException) { /* an unreadable value counts as not set */ }
        }
        lock (_gate) { _fromSetting = [.. list]; }
        Rebuild();
    }

    /// <summary>Looks the host names up again now (the timer does it every <see cref="RefreshEvery"/>).</summary>
    public void Refresh() => Rebuild();

    /// <summary>The check of a request, cheap: an array of networks that is swapped as a whole.</summary>
    public bool IsTrusted(IPAddress? address)
    {
        if (address is null) return false;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        foreach (var n in _networks) if (n.Contains(address)) return true;
        return false;
    }

    /// <summary>
    /// While nothing is set: the first request from a private address (not this machine) that carries an X-Forwarded-* header logs one warning for the process and is remembered for the Installation page.
    /// Nothing of the request is logged but the address of the connection.
    /// </summary>
    public void Watch(HttpContext ctx)
    {
        if (!_unset || _ignoredSeen) return;
        if (ctx.Connection.RemoteIpAddress is not { } remote) return;
        if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
        if (!IsPrivate(remote)) return;
        var h = ctx.Request.Headers;
        if (!h.ContainsKey("X-Forwarded-For") && !h.ContainsKey("X-Forwarded-Proto") && !h.ContainsKey("X-Forwarded-Host")) return;
        _ignoredSeen = true;
        if (Interlocked.Exchange(ref _warned, 1) == 0)
            _log?.LogWarning("A proxy sends forwarded headers but {Setting} / {Env} is not set; they are ignored (connection from {Remote}).", SettingKey, EnvName, remote);
    }

    private static bool IsPrivate(IPAddress a)
    {
        foreach (var n in PrivateNetworks) if (n.Contains(a)) return true;
        return false;
    }

    private void Rebuild()
    {
        lock (_gate)
        {
            var entries = _env.Concat(_fromSetting).ToArray();
            var nets = new List<IPNetwork>();
            var names = new List<string>();
            foreach (var entry in entries)
            {
                if (TryParseNetwork(entry, out var net)) nets.Add(net);
                else if (!names.Contains(entry, StringComparer.OrdinalIgnoreCase)) names.Add(entry);
            }
            foreach (var gone in _good.Keys.Where(k => !names.Contains(k, StringComparer.OrdinalIgnoreCase)).ToArray()) _good.Remove(gone);
            _failing.RemoveWhere(f => !names.Contains(f, StringComparer.OrdinalIgnoreCase));
            foreach (var name in names)
            {
                try
                {
                    var found = _resolve(name);
                    if (found.Length == 0) throw new InvalidOperationException("no address");
                    _good[name] = [.. found.Select(a => a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).Select(a => new IPNetwork(a, a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128))];
                    _failing.Remove(name);
                }
                catch (Exception)
                {
                    if (_failing.Add(name)) _log?.LogWarning("The proxy host name {Host} could not be resolved; {State}.", name, _good.ContainsKey(name) ? "the last good addresses stay" : "it is not trusted until it resolves");
                }
            }
            _networks = entries.Length == 0 ? Loopback : [.. nets, .. names.SelectMany(n => _good.TryGetValue(n, out var g) ? g : [])];
            _unset = entries.Length == 0;
            if (names.Count > 0) _timer ??= new Timer(_ => { try { Refresh(); } catch (Exception) { /* the next round tries again */ } }, null, RefreshEvery, RefreshEvery);
            else { _timer?.Dispose(); _timer = null; }
        }
    }

    private static IPAddress[] Lookup(string name)
    {
        var task = Dns.GetHostAddressesAsync(name);
        if (!task.Wait(TimeSpan.FromSeconds(3))) throw new TimeoutException();
        return task.Result;
    }

    public void Dispose()
    {
        lock (_gate) { _timer?.Dispose(); _timer = null; }
    }

    /// <summary>An address, a network or a host name.</summary>
    public static bool IsEntry(string text) => TryParseNetwork(text, out _) || IsHostName(text);

    /// <summary>A name as a Docker service or a host has it: letters, digits, dot, hyphen and underscore, at least one letter (a number that is no address is not a name).</summary>
    public static bool IsHostName(string text) => text.Length is > 0 and <= 253 && HostName.IsMatch(text) && text.Any(char.IsAsciiLetter);

    /// <summary>An address ("192.0.2.10") or a network ("192.0.2.0/24").</summary>
    public static bool TryParseNetwork(string text, out IPNetwork network)
    {
        if (IPNetwork.TryParse(text, out network)) return true;
        if (IPAddress.TryParse(text, out var a)) { network = new IPNetwork(a, a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128); return true; }
        return false;
    }
}
