using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Web;
using Base.Paperless;

namespace Base.Tests;

/// <summary>A clock for the waits of the client: every timer fires at once and its time is written down, so a test sees how long the client WOULD have waited.</summary>
internal sealed class RecordingTime : TimeProvider
{
    private readonly List<TimeSpan> _waits = [];

    public override DateTimeOffset GetUtcNow() => new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);

    public IReadOnlyList<TimeSpan> Waits { get { lock (_waits) return [.. _waits]; } }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        lock (_waits) _waits.Add(dueTime);
        ThreadPool.QueueUserWorkItem(_ => callback(state));
        return new Spent();
    }

    private sealed class Spent : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>The handler that stands in for the network: answers each request by a function, writes the requests down and counts how many are in flight at once.</summary>
internal sealed class PaperlessFake(Func<HttpRequestMessage, int, Task<HttpResponseMessage>> answer) : HttpMessageHandler
{
    private int _inFlight, _max, _calls;
    private readonly List<(string Method, Uri Uri, string? Authorization)> _requests = [];

    public int MaxInFlight => Volatile.Read(ref _max);
    public int Calls => Volatile.Read(ref _calls);
    public IReadOnlyList<(string Method, Uri Uri, string? Authorization)> Requests { get { lock (_requests) return [.. _requests]; } }

    public PaperlessFake(Func<HttpRequestMessage, HttpResponseMessage> answer) : this((r, _) => Task.FromResult(answer(r))) { }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        lock (_requests) _requests.Add((request.Method.Method, request.RequestUri!, request.Headers.Authorization?.ToString()));
        var call = Interlocked.Increment(ref _calls);
        var now = Interlocked.Increment(ref _inFlight);
        int seen;
        while ((seen = Volatile.Read(ref _max)) < now && Interlocked.CompareExchange(ref _max, now, seen) != seen) { }
        try { return await answer(request, call); }
        finally { Interlocked.Decrement(ref _inFlight); }
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
}

/// <summary>A body of a given length that is made while it is read and cannot be asked for its length, and counts what was taken.</summary>
internal sealed class LazyStream(byte[] prefix, long total) : Stream
{
    private long _position;

    public long Served => _position;
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => _position; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        var n = (int)Math.Min(buffer.Length, total - _position);
        for (var i = 0; i < n; i++) buffer[i] = _position + i < prefix.Length ? prefix[_position + i] : (byte)'x';
        _position += n;
        return n;
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => ValueTask.FromResult(Read(buffer.Span));
}

internal sealed record FakeDoc(long Id, string Title, long Type, DateTimeOffset Modified, string Content = "made-up text");

/// <summary>A made-up Paperless that answers the reader's requests from a list of documents: filters, order, pages, the text and the file of each.</summary>
internal sealed class MadeUpPaperless
{
    public const string Token = "tok-test-0123456789abcdef";

    public List<FakeDoc> Docs { get; } = [];
    public List<(long Id, string Name)> Types { get; } = [(1, "Rechnung"), (2, "Vertrag")];
    public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    /// <summary>Called before a list answer is made, so a test changes the documents in the middle of a walk.</summary>
    public Action<HttpRequestMessage>? Before { get; set; }

    public PaperlessFake Handler { get; }

    /// <summary>Documents whose own address always answers 500 while the rest of the server works.</summary>
    public HashSet<long> Broken { get; } = [];

    /// <summary>The documents' own addresses, and with <see cref="Down"/> everything, answer 500.</summary>
    public bool Down { get; set; }

    public MadeUpPaperless() => Handler = new PaperlessFake(Answer);

    public FakeDoc Add(long id, string title, long type = 1, string content = "made-up text")
    {
        Now = Now.AddMinutes(1);
        var doc = new FakeDoc(id, title, type, Now, content);
        lock (Docs) Docs.Add(doc);
        return doc;
    }

    public void Change(long id, string? title = null)
    {
        Now = Now.AddMinutes(1);
        lock (Docs)
        {
            var at = Docs.FindIndex(d => d.Id == id);
            Docs[at] = Docs[at] with { Modified = Now, Title = title ?? Docs[at].Title };
        }
    }

    public static byte[] Pdf { get; } = [.. "%PDF-1.7\n"u8, .. new byte[200]];

    private HttpResponseMessage Answer(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (request.Headers.Authorization?.Parameter != Token) return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        var q = HttpUtility.ParseQueryString(request.RequestUri.Query);
        if (Down) return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        if (path == "/api/document_types/") return PaperlessFake.Json(JsonSerializer.Serialize(new { next = (string?)null, results = Types.Select(t => new { id = t.Id, name = t.Name }) }));
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts is ["api", "documents"]) { Before?.Invoke(request); return List(q); }
        FakeDoc? doc;
        lock (Docs) doc = parts.Length >= 3 && long.TryParse(parts[2], out var id) ? Docs.FirstOrDefault(d => d.Id == id) : null;
        if (doc is null) return new HttpResponseMessage(HttpStatusCode.NotFound);
        if (Broken.Contains(doc.Id)) return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        if (parts.Length == 4 && parts[3] == "download") return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Pdf) };
        return PaperlessFake.Json(JsonSerializer.Serialize(new { id = doc.Id, title = doc.Title, created = "2026-11-30", modified = doc.Modified.ToString("O"), document_type = doc.Type, tags = Array.Empty<long>(), content = doc.Content, original_file_name = $"d{doc.Id}.pdf" }));
    }

    private HttpResponseMessage List(System.Collections.Specialized.NameValueCollection q)
    {
        IEnumerable<FakeDoc> found;
        lock (Docs) found = Docs.ToList();
        if (q["id__gt"] is { } after) found = found.Where(d => d.Id > long.Parse(after, CultureInfo.InvariantCulture));
        if (q["modified__gt"] is { } since) found = found.Where(d => d.Modified > DateTimeOffset.Parse(since, CultureInfo.InvariantCulture));
        if (q["document_type__id__in"] is { } types) { var set = types.Split(',').Select(long.Parse).ToHashSet(); found = found.Where(d => set.Contains(d.Type)); }
        found = q["ordering"] == "-modified" ? found.OrderByDescending(d => d.Modified) : found.OrderBy(d => d.Id);
        var all = found.ToList();
        var size = int.Parse(q["page_size"]!, CultureInfo.InvariantCulture);
        var page = int.Parse(q["page"] ?? "1", CultureInfo.InvariantCulture);
        var items = all.Skip((page - 1) * size).Take(size).Select(d => new { id = d.Id, title = d.Title, created = "2026-11-30", modified = d.Modified.ToString("O"), document_type = d.Type, tags = Array.Empty<long>() });
        var next = page * size < all.Count ? $"http://elsewhere.example.com/api/documents/?page={page + 1}" : null;
        return PaperlessFake.Json(JsonSerializer.Serialize(new { count = all.Count, next, results = items }));
    }
}
