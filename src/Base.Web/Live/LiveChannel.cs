using System.Text;
using System.Threading.Channels;
using Base.Core;
using Base.Service;
using Microsoft.AspNetCore.Routing;

namespace Base.Web;

/// <summary>One event of a live stream: a name (<c>changed</c>) and a text the page defines (often JSON).</summary>
public readonly record struct LiveEvent(string Name, string Data);

/// <summary>What a stream holds while it waits; disposing it ends the wait and frees its room.</summary>
public sealed class LiveSubscription : IDisposable
{
    private readonly Action _off;
    internal LiveSubscription(Channel<LiveEvent> channel, Action off) { Reader = channel.Reader; _off = off; }
    public ChannelReader<LiveEvent> Reader { get; }
    public void Dispose() => _off();
}

/// <summary>
/// The live channel of the server (1.0 step 7d): topics in this process, which a stream subscribes to and a write or a job publishes to. A subscriber keeps at most <see cref="Backlog"/> events; when a slow reader falls behind the OLDEST are dropped,
/// so a publisher never waits and never grows memory. In this process only; with several instances the news must cross by the database's <c>NOTIFY</c> (see <see cref="WriteNotifier"/>), which is not built.
/// </summary>
public sealed class LiveHub
{
    public const int Backlog = 64;
    private readonly Dictionary<string, List<Channel<LiveEvent>>> _topics = [];
    private readonly object _gate = new();

    private static bool Plain(string name) => name.Length is > 0 and <= 40 && name.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '_' or '-');

    public void Publish(string topic, string name, string data = "")
    {
        if (!Plain(name)) throw new ArgumentException("An event name is 1 to 40 characters of a-z, 0-9, dot, dash, underscore.", nameof(name));
        Channel<LiveEvent>[] targets;
        lock (_gate) targets = _topics.TryGetValue(topic, out var list) ? [.. list] : [];
        foreach (var t in targets) t.Writer.TryWrite(new LiveEvent(name, data));
    }

    public LiveSubscription Subscribe(string topic)
    {
        var channel = Channel.CreateBounded<LiveEvent>(new BoundedChannelOptions(Backlog) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
        lock (_gate)
        {
            if (!_topics.TryGetValue(topic, out var list)) _topics[topic] = list = [];
            list.Add(channel);
        }
        return new LiveSubscription(channel, () =>
        {
            lock (_gate)
            {
                if (_topics.TryGetValue(topic, out var list) && list.Remove(channel) && list.Count == 0) _topics.Remove(topic);
            }
            channel.Writer.TryComplete();
        });
    }

    /// <summary>How many subscribers a topic has (for tests and the page of performance).</summary>
    public int Subscribers(string topic) { lock (_gate) return _topics.TryGetValue(topic, out var l) ? l.Count : 0; }
}

/// <summary>How a live stream behaves; the defaults are the ones to keep, and a test shortens the times.</summary>
public sealed record LiveOptions
{
    /// <summary>A comment line every so often keeps a proxy from closing a quiet stream.</summary>
    public TimeSpan Heartbeat { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>A stream ends after this long and the browser reconnects, so the session is looked at again (a person who was blocked or signed out is not kept for ever).</summary>
    public TimeSpan MaxAge { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Open streams one person may have (a few tabs); one more is refused with 429.</summary>
    public int PerPerson { get; init; } = 4;
}

/// <summary>The streams the host maps, and how many each person has open. One list, so a test can compare it with the endpoints the host really maps (SEC-03).</summary>
public sealed class LiveStreams
{
    private readonly Dictionary<Guid, int> _open = [];
    private readonly List<(string Method, string Path)> _mapped = [];

    public IReadOnlyList<(string Method, string Path)> Mapped { get { lock (_open) return [.. _mapped]; } }

    internal void Add(string path) { lock (_open) _mapped.Add(("GET", path)); }

    public int Open(Guid person) { lock (_open) return _open.GetValueOrDefault(person); }

    internal bool TryOpen(Guid person, int max)
    {
        lock (_open)
        {
            var n = _open.GetValueOrDefault(person);
            if (n >= max) return false;
            _open[person] = n + 1;
            return true;
        }
    }

    internal void Close(Guid person)
    {
        lock (_open)
        {
            var n = _open.GetValueOrDefault(person) - 1;
            if (n <= 0) _open.Remove(person); else _open[person] = n;
        }
    }
}

public static class LiveChannel
{
    /// <summary>
    /// Maps a server-sent event stream (<c>GET path</c>) guarded as a page is: a session, the permission, the same-origin fetch; the answer is <c>text/event-stream</c>, never kept (<c>no-store</c>), with a heartbeat. The request's read connection
    /// is given back BEFORE the stream waits (a stream must not hold it, design 1.0 risk 10), a person has at most <see cref="LiveOptions.PerPerson"/> streams (429 beyond), and a stream ends after <see cref="LiveOptions.MaxAge"/> so the session is
    /// checked again when the browser reconnects. <paramref name="topic"/> names the topic of a caller (<c>"items:" + caller.UserId</c>); what it publishes to is the app's own (<see cref="LiveHub.Publish"/>, a <see cref="WriteNotifier"/> handler).
    /// The path is on the one list a test compares (<see cref="LiveStreams.Mapped"/>); keep it under <c>/api/live/</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapLiveStream(this IEndpointRouteBuilder endpoints, string path, string permission, Func<Caller, string> topic)
    {
        if (!path.StartsWith("/api/live/", StringComparison.Ordinal)) throw new ArgumentException("A live stream lies under /api/live/.", nameof(path));
        var sp = endpoints.ServiceProvider;
        var hub = sp.GetRequiredService<LiveHub>();
        var streams = sp.GetRequiredService<LiveStreams>();
        var options = sp.GetService<LiveOptions>() ?? new LiveOptions();
        var app = sp.GetRequiredService<AppId>();
        streams.Add(path);
        endpoints.MapGet(path, async (HttpContext ctx) =>
        {
            Base.Service.SecurityHeaders.Apply(ctx);
            var request = ctx.Request;
            var ct = ctx.RequestAborted;
            if (!RequestChecks.FetchSiteOk(request)) { await HttpErrors.WriteAsync(ctx, Error.Forbidden("request.refused", "Request refused.")); return; }
            var scope = ctx.RequestServices.GetRequiredService<RequestScope>();
            var caller = await scope.ResolveCallerAsync(request.Cookies[Cookies.SessionName(app, request.IsHttps)], ct);
            if (caller is null) { await HttpErrors.WriteAsync(ctx, Error.Unauthorized()); return; }
            if (!scope.Allows(permission)) { await HttpErrors.WriteAsync(ctx, Error.Forbidden()); return; }
            await scope.Sql.ReleaseAsync();          // the stream waits for a long time: it holds no connection while it does
            if (!streams.TryOpen(caller.UserId, options.PerPerson)) { await HttpErrors.WriteAsync(ctx, Error.TooMany(5)); return; }
            try
            {
                using var sub = hub.Subscribe(topic(caller));
                var response = ctx.Response;
                response.StatusCode = StatusCodes.Status200OK;
                response.ContentType = "text/event-stream; charset=utf-8";
                response.Headers.CacheControl = "no-store";
                response.Headers["X-Accel-Buffering"] = "no";            // a proxy in front must not hold the events back
                await WriteAsync(response, ": ready\n\n", ct);
                using var age = CancellationTokenSource.CreateLinkedTokenSource(ct);
                age.CancelAfter(options.MaxAge);
                try
                {
                    while (!age.IsCancellationRequested)
                    {
                        using var beat = CancellationTokenSource.CreateLinkedTokenSource(age.Token);
                        beat.CancelAfter(options.Heartbeat);
                        try
                        {
                            if (!await sub.Reader.WaitToReadAsync(beat.Token)) break;
                            while (sub.Reader.TryRead(out var e)) await WriteAsync(response, Frame(e), ct);
                        }
                        catch (OperationCanceledException) when (beat.IsCancellationRequested && !age.IsCancellationRequested) { await WriteAsync(response, ": ping\n\n", ct); }
                    }
                }
                catch (OperationCanceledException) { /* the person left, or the stream is old: the browser reconnects */ }
            }
            finally { streams.Close(caller.UserId); }
        }).ExcludeFromDescription();
        return endpoints;
    }

    private static async Task WriteAsync(HttpResponse response, string text, CancellationToken ct)
    {
        await response.WriteAsync(text, Encoding.UTF8, ct);
        await response.Body.FlushAsync(ct);
    }

    /// <summary>The wire form of one event: its name, and its data one <c>data:</c> line per line of text (a line break in data must not end the event).</summary>
    internal static string Frame(LiveEvent e)
    {
        var b = new StringBuilder("event: ").Append(e.Name).Append('\n');
        foreach (var line in e.Data.Split('\n')) b.Append("data: ").Append(line.TrimEnd('\r')).Append('\n');
        return b.Append('\n').ToString();
    }
}
