using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using Base.Core;
using Microsoft.Extensions.Logging;

namespace Base.Web.Files;

/// <summary>What <see cref="PathThumbs.AskAsync"/> answers: an error (always the one 404, except a wait: 429), the browser's tag is current (<see cref="File"/> is null: 304), or the thumbnail on disk to send.</summary>
internal readonly record struct PathThumbAnswer(Error? Error, string? Etag, string? File);

/// <summary>
/// The thumbnails of the pictures an app reaches by place and path (FILE-08, decision 686): a WebP of at most <see cref="Side"/> pixels on its longest side (quality 80, no metadata), made from the bytes the app opens as the person, kept under
/// <c>BASE_DATA/cache/path-thumbs/&lt;sha256&gt;.webp</c> (never inside a person's place). The name is a hash of the person, the place, the path, the size and the time of the file, so a changed file gets a new one and TWO PEOPLE NEVER SHARE ONE (a place such as "mine" is
/// a different folder for each of them, and the app's answer to <see cref="IPathFiles.StatAsync"/> is asked for every request, as that person: a cached picture is only ever sent after the app said the person may see the file).
/// The decoding is the limited one of <see cref="PictureDecoder"/>. At most <see cref="Parallel"/> are rendered at once (a request that cannot get its turn in <see cref="Wait"/> is told to wait: 429 <c>paths.busy</c>), one person has at most <see cref="PerPerson"/> open and asks
/// at most <see cref="PerMinute"/> times a minute; the source is at most <see cref="MaxSource"/> bytes and must be a png, jpeg, gif or webp by its FIRST BYTES (<see cref="FileKinds.Sniff"/>), never by its name. Everything else, a folder, no picture, a path the app refuses, is one 404.
/// </summary>
internal sealed class PathThumbs(string dataFolder, PathApp app, RateLimit limit, TimeProvider clock, ILogger<PathThumbs> log)
{
    public const int Side = PictureDecoder.Side, Quality = PictureDecoder.Quality, Parallel = 2, PerPerson = 16, PerMinute = 600, SweepEvery = 200;

    /// <summary>The largest source: 100 MB (a larger file is no thumbnail's business).</summary>
    public const long MaxSource = 100L * 1024 * 1024;

    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(10), MaxAge = TimeSpan.FromDays(30), TempAge = TimeSpan.FromHours(1);

    private readonly SemaphoreSlim _turns = new(Parallel, Parallel);
    private readonly PerPersonGate _open = new();
    private readonly string _thumbs = Path.Combine(dataFolder, "cache", "path-thumbs"), _temp = Path.Combine(dataFolder, "cache", "tmp");
    private int _made, _sweeping;

    /// <summary>How long a request waits for its turn to render; <see cref="Wait"/>, changed only by a test.</summary>
    internal TimeSpan WaitFor { get; set; } = Wait;

    /// <summary>The name of a thumbnail: everything that makes it a different picture, the person first.</summary>
    public static string KeyOf(Guid person, string place, string path, long size, DateTimeOffset modified) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{person:N}|{place}|{path}|{Side}|{size}|{modified.UtcTicks}"))).ToLowerInvariant();

    /// <summary>The tag of the answer: from the same key, so it changes exactly when the thumbnail does.</summary>
    public static string EtagOf(string key) => "\"" + key[..32] + "\"";

    public string PathOf(string key) => Path.Combine(_thumbs, key + ".webp");

    public bool Has(string key) => File.Exists(PathOf(key));

    /// <summary>Whether the tags the browser sent (<c>If-None-Match</c>) name <paramref name="etag"/>: a list, a weak mark ignored; <c>*</c> is not taken for a match.</summary>
    public static bool Matches(string? ifNoneMatch, string etag)
    {
        if (string.IsNullOrEmpty(ifNoneMatch) || ifNoneMatch.Length > 2000) return false;
        foreach (var part in ifNoneMatch.Split(','))
        {
            var tag = part.Trim();
            if (tag.StartsWith("W/", StringComparison.Ordinal)) tag = tag[2..];
            if (string.Equals(tag, etag, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>
    /// The one question of the door (FILE-08). Order: the person's rate, the place and the path (<see cref="PathRules"/>), the app's look as <see cref="PathUse.Thumb"/> (a file of at most <see cref="MaxSource"/>), the tag (a match is 304 before anything is opened), the cache, then the
    /// render under the person's open places and a turn. Never throws but for cancellation.
    /// </summary>
    public async Task<PathThumbAnswer> AskAsync(Guid person, string? place, string? path, string? ifNoneMatch, CancellationToken ct)
    {
        if (!limit.Allow("pthumb", person.ToString("N"), PerMinute, out var wait)) return new(Rated(wait), null, null);
        if (PathRules.Place(place) is not { } p || PathRules.Normalize(path) is not { } file) return Gone;
        var entry = await app.StatAsync(person, p, file, PathUse.Thumb, ct);
        if (entry is null || entry.Size < 1 || entry.Size > MaxSource) return Gone;
        var key = KeyOf(person, p, file, entry.Size, entry.Modified);
        var etag = EtagOf(key);
        if (Matches(ifNoneMatch, etag)) { Touch(key); return new(null, etag, null); }
        if (Has(key)) { Touch(key); return new(null, etag, PathOf(key)); }
        using var slot = _open.TryEnter(person, PerPerson);
        if (slot is null) return new(Busy(), null, null);
        if (!await _turns.WaitAsync(WaitFor, ct)) return new(Busy(), null, null);
        try
        {
            if (Has(key)) return new(null, etag, PathOf(key));         // another request made it while this one waited for its turn
            return await MakeAsync(person, p, file, entry, key, ct) ? new(null, etag, PathOf(key)) : Gone;
        }
        finally { _turns.Release(); }
    }

    private static PathThumbAnswer Gone => new(Error.NotFound(), null, null);

    private static Error Busy() => new(ErrorKind.TooMany, "paths.busy", "There are too many thumbnails being made at once. Wait a moment.", RetryAfter: 5);

    private static Error Rated(int wait) => new(ErrorKind.TooMany, "paths.rate_limited", "Too many requests. Wait a moment.", RetryAfter: wait);

    /// <summary>Opens the file as the person, checks it is the file that was looked at and a picture by its first bytes, and renders it. False for anything that is no thumbnail (the caller answers the one 404); a fault of ours is logged.</summary>
    private async Task<bool> MakeAsync(Guid person, string place, string path, PathEntry entry, string key, CancellationToken ct)
    {
        if (!PictureDecoder.Ready(log)) return false;
        string? input = null, output = null;
        try
        {
            await using var opened = await app.OpenAsync(person, place, path, PathUse.Thumb, ct);
            if (opened is null || opened.Length != entry.Size || PathLinks.Stamp(opened.Modified) != PathLinks.Stamp(entry.Modified) || opened.Length > MaxSource) return false;       // not the file that was looked at: no thumbnail of it
            var head = new byte[16];
            var n = await opened.Stream.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);
            if (!FileKinds.IsImage(FileKinds.Sniff(head.AsSpan(0, n)))) return false;
            Directory.CreateDirectory(_thumbs);
            Directory.CreateDirectory(_temp);
            input = Path.Combine(_temp, "pt-" + Guid.NewGuid().ToString("N") + ".src");
            var copied = 0L;
            await using (var copy = new FileStream(input, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await copy.WriteAsync(head.AsMemory(0, n), ct);
                copied = n;
                var buffer = ArrayPool<byte>.Shared.Rent(81920);
                try
                {
                    int read;
                    while ((read = await opened.Stream.ReadAsync(buffer, ct)) > 0)
                    {
                        copied += read;
                        if (copied > opened.Length) return false;         // more than it said it has
                        await copy.WriteAsync(buffer.AsMemory(0, read), ct);
                    }
                }
                finally { ArrayPool<byte>.Shared.Return(buffer); }
            }
            if (copied != opened.Length) return false;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(PictureDecoder.Timeout);
            var bytes = await Task.Run(() => PictureDecoder.Render(input, timeout.Token), timeout.Token);
            if (bytes is null) { log.LogInformation("A picture is too large for a thumbnail."); return false; }
            output = Path.Combine(_temp, "pt-" + Guid.NewGuid().ToString("N") + ".out");
            await File.WriteAllBytesAsync(output, bytes, ct);
            File.Move(output, PathOf(key), overwrite: true);
            output = null;
            if (Interlocked.Increment(ref _made) % SweepEvery == 0) SweepInBackground();
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e)
        {
            log.LogWarning(e, "No thumbnail could be made for a picture of a place; it stays without one.");
            return false;
        }
        finally
        {
            TryDelete(input);
            TryDelete(output);
        }
    }

    /// <summary>A thumbnail that is asked for stays: a hit moves its time up (at most once a day) so the sweep, which takes what nobody asked for in 30 days, never takes one in use.</summary>
    private void Touch(string key)
    {
        try
        {
            var path = PathOf(key);
            var now = clock.GetUtcNow().UtcDateTime;
            if (File.Exists(path) && now - File.GetLastWriteTimeUtc(path) > TimeSpan.FromDays(1)) File.SetLastWriteTimeUtc(path, now);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a time that is not moved up only makes the sweep earlier */ }
    }

    private void SweepInBackground()
    {
        if (Interlocked.Exchange(ref _sweeping, 1) != 0) return;
        _ = Task.Run(() => { try { Sweep(); } finally { Volatile.Write(ref _sweeping, 0); } });
    }

    /// <summary>Takes away the thumbnails nobody asked for in 30 days (by the later of the last read and the last write) and the leftovers of the temporary folder older than an hour. Nothing else: no other file of the cache, no other folder.</summary>
    public void Sweep()
    {
        try
        {
            var now = clock.GetUtcNow().UtcDateTime;
            if (Directory.Exists(_thumbs))
                foreach (var f in Directory.EnumerateFiles(_thumbs, "*.webp"))
                    if (now - File.GetLastAccessTimeUtc(f) > MaxAge && now - File.GetLastWriteTimeUtc(f) > MaxAge) TryDelete(f);
            if (Directory.Exists(_temp))
                foreach (var f in Directory.EnumerateFiles(_temp))
                    if (now - File.GetLastWriteTimeUtc(f) > TempAge) TryDelete(f);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log.LogWarning(e, "The path thumbnail cache could not be swept."); }
    }

    private static void TryDelete(string? path)
    {
        if (path is null) return;
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a leftover; the sweep takes it */ }
    }
}
