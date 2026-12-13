using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Base.Web.Files;

/// <summary>What the base wants of a file an app reaches by place and path (decision 685, FILE-07, FILE-08): <c>Thumb</c> for a thumbnail, <c>Share</c> for a share link. The app decides per use which places it opens (Files: only its own places may be shared, no root place gets a thumbnail).</summary>
public enum PathUse { Thumb, Share }

/// <summary>What the app says of a file at a path: its size in bytes and when it was last changed. A link keeps both and refuses to open when either differs later (FILE-07).</summary>
public sealed record PathEntry(long Size, DateTimeOffset Modified);

/// <summary>
/// A file opened by the app for reading: the stream, its length and its modified time (both read from the OPENED handle, the numbers the base trusts for the answer, never the earlier look; the base refuses a file whose size or time differs from what <see cref="IPathFiles.StatAsync"/> said) and what must be given back when it is done (<paramref name="owner"/>: a session, a connection). Disposing closes the stream first, then the owner.
/// </summary>
public sealed class PathStream(Stream stream, long length, DateTimeOffset modified, IAsyncDisposable? owner = null) : IAsyncDisposable
{
    private int _disposed;

    public Stream Stream => stream;

    public long Length => length;

    public DateTimeOffset Modified => modified;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try { await stream.DisposeAsync(); }
        finally { if (owner is not null) await owner.DisposeAsync(); }
    }
}

/// <summary>
/// The seam of the files an app reaches by PLACE and PATH instead of an id of the base's own store (decision 685): the app implements it and registers it (<c>AddSingleton&lt;IPathFiles, ...&gt;</c>) together with <see cref="BaseAppOptions.PathFiles"/>; the base then makes thumbnails of
/// its pictures (FILE-08) and share links to its files (FILE-07). The base calls it ONLY with a place and a path it has checked (<see cref="PathRules"/>), and only as the person the link or the request belongs to. The app answers <c>null</c> for everything the person may not use in that way:
/// not there, a folder, a path that leaves the place (also through a symbolic link), a place that is not allowed for this use, a file over its size limit. It never throws (the base treats a fault as <c>null</c> and logs it) except for cancellation.
/// </summary>
public interface IPathFiles
{
    /// <summary>What the person sees at <paramref name="path"/> of <paramref name="place"/> for this use: a file, never a folder; null otherwise.</summary>
    Task<PathEntry?> StatAsync(Guid person, string place, string path, PathUse use, CancellationToken ct);

    /// <summary>The file opened for reading, as the person; null for everything <see cref="StatAsync"/> answers null for. The base disposes the result.</summary>
    Task<PathStream?> OpenAsync(Guid person, string place, string path, PathUse use, CancellationToken ct);

    /// <summary>Told after a link was made (<paramref name="made"/>, <paramref name="days"/> says how long) or taken back (<paramref name="days"/> is 0): the app writes its own history from it. The default does nothing. A fault here never undoes the link.</summary>
    Task LinkChangedAsync(Guid person, string place, string path, bool made, int days, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>
/// What a place and a path must look like BEFORE the app is asked (FILE-07, FILE-08): the base checks them once, in one place, so an app never meets a path with <c>..</c>, a backslash or a control character from a request. The rules are the smallest set that keeps a path inside its place by
/// shape; whether the file is really inside the place (symbolic links) stays the app's answer. Both return the cleaned value, or null when it is refused.
/// </summary>
public static class PathRules
{
    public const int MaxPath = 4096, MaxPlace = 64;

    /// <summary>A place id: a lower-case letter or digit first, then letters, digits, <c>_</c> and <c>-</c>, at most 64 (<c>^[a-z0-9][a-z0-9_-]{0,63}$</c>). Null when it is not one.</summary>
    public static string? Place(string? place)
    {
        if (place is not { Length: >= 1 and <= MaxPlace }) return null;
        for (var i = 0; i < place.Length; i++)
        {
            var c = place[i];
            var ok = c is (>= 'a' and <= 'z') or (>= '0' and <= '9') || (i > 0 && c is '_' or '-');
            if (!ok) return null;
        }
        return place;
    }

    /// <summary>
    /// A path of a file inside a place: it starts with <c>/</c>, has at most 4096 characters, holds no <c>\</c>, no NUL, no control, format, line or paragraph separator character and no unpaired surrogate, and none of its segments is <c>.</c> or <c>..</c>; <c>//</c> is collapsed and a trailing <c>/</c> is dropped.
    /// <c>/</c> alone (the place itself) is refused: a file is never the root. Null when refused. The result is what the base stores and passes on; calling it again changes nothing.
    /// </summary>
    public static string? Normalize(string? path)
    {
        if (path is not { Length: >= 2 and <= MaxPath } || path[0] != '/') return null;
        for (var i = 0; i < path.Length; i++)
        {
            var c = path[i];
            if (c == '\\' || c == '\0') return null;
            if (char.IsSurrogate(c))
            {
                if (!char.IsHighSurrogate(c) || i + 1 >= path.Length || !char.IsLowSurrogate(path[i + 1])) return null;
                i++;
                continue;
            }
            if (char.IsControl(c)) return null;
            if (CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) return null;
        }
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(s => s is "." or "..")) return null;
        return new StringBuilder(path.Length).Append('/').AppendJoin('/', segments).ToString();
    }

    /// <summary>The name of the file: the last segment of a normalized path.</summary>
    public static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];
}

/// <summary>
/// The ONE way the base asks the app's <see cref="IPathFiles"/> (FILE-07, FILE-08): every call checks the place and the path with <see cref="PathRules"/> FIRST and never reaches the app with a value that is not already clean; a fault of the app, or a size that makes no sense, is a <c>null</c> answer
/// (logged), never an exception. Without an <see cref="IPathFiles"/> registered it answers null for everything (the start stops before that, <see cref="BaseApp.MapBase"/>).
/// </summary>
internal sealed class PathApp(IEnumerable<IPathFiles> registered, ILogger<PathApp> log)
{
    private readonly IPathFiles? _files = registered.LastOrDefault();

    public bool Has => _files is not null;

    public async Task<PathEntry?> StatAsync(Guid person, string place, string path, PathUse use, CancellationToken ct)
    {
        if (_files is null || person == Guid.Empty || place is null || path is null || PathRules.Place(place) != place || PathRules.Normalize(path) != path) return null;
        try { return await _files.StatAsync(person, place, path, use, ct) is { Size: >= 0 } entry ? entry : null; }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "The app's path files failed to look at a file (place {Place}); it counts as not there.", place);
            return null;
        }
    }

    public async Task<PathStream?> OpenAsync(Guid person, string place, string path, PathUse use, CancellationToken ct)
    {
        if (_files is null || person == Guid.Empty || place is null || path is null || PathRules.Place(place) != place || PathRules.Normalize(path) != path) return null;
        try { return await _files.OpenAsync(person, place, path, use, ct) is { Length: >= 0 } opened ? opened : null; }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "The app's path files failed to open a file (place {Place}); it counts as not there.", place);
            return null;
        }
    }

    /// <summary>Tells the app a link was made or taken back; a fault is logged and never undoes the link.</summary>
    public async Task LinkChangedAsync(Guid person, string place, string path, bool made, int days, CancellationToken ct)
    {
        if (_files is null) return;
        try { await _files.LinkChangedAsync(person, place, path, made, days, ct); }
        catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "The app's path files failed to note a link (place {Place}).", place); }
    }
}

/// <summary>How many of something one person (or one maker of links) may have open at once: a place is taken before the work and given back when it ends, however it ends. Counted in memory.</summary>
internal sealed class PerPersonGate
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, int> _open = new();

    /// <summary>A place for the person, or null when they hold <paramref name="max"/> already. Dispose it when the work ends.</summary>
    public IDisposable? TryEnter(Guid person, int max)
    {
        var now = _open.AddOrUpdate(person, 1, (_, n) => n + 1);
        if (now <= max) return new Place(this, person);
        Leave(person);
        return null;
    }

    private void Leave(Guid person)
    {
        if (_open.AddOrUpdate(person, 0, (_, n) => n - 1) <= 0) _open.TryRemove(new KeyValuePair<Guid, int>(person, 0));
    }

    private sealed class Place(PerPersonGate owner, Guid person) : IDisposable
    {
        private int _left;
        public void Dispose() { if (Interlocked.Exchange(ref _left, 1) == 0) owner.Leave(person); }
    }
}
