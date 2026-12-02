using System.Security.Cryptography;
using Microsoft.Extensions.Primitives;

namespace Base.Ui;

/// <summary>
/// A post that was answered with "confirm it is you first" (AUTH-15), kept on the server so the person's one press is enough: after the proof the server runs it again itself (<see cref="PageRunner"/>), as the same page, for the same session.
/// It holds the address of the page (path, query, route values) and EVERY field of the form, secrets included (a typed key must survive the round trip, or the person would have to type it again), so it is never rendered, never logged and never
/// written anywhere: <see cref="ToString"/> says nothing, nothing reads the fields back except the re-run, and the memory is the memory of this process only (a restart forgets it, which is safe: the person presses again).
/// </summary>
internal sealed class ResumedPost
{
    public required Guid Session { get; init; }

    /// <summary>The page that took the post; the re-run is its <c>Post</c>.</summary>
    public required PageRunner Runner { get; init; }

    /// <summary>The path of the page as it was posted (a path of this server), and its query string including the <c>?</c> (or empty).</summary>
    public required string Path { get; init; }
    public required string Query { get; init; }

    /// <summary>The values of the page's route (<c>{id}</c>), as the router found them.</summary>
    public required IReadOnlyDictionary<string, string> Route { get; init; }

    /// <summary>The form as posted, without the token field. Secrets are in here: see the class text.</summary>
    public required IReadOnlyDictionary<string, StringValues> Fields { get; init; }

    /// <summary>The form token the original post carried (null when it came with the script header instead), checked again against the session's at the re-run.</summary>
    public string? Token { get; init; }

    public DateTimeOffset Until { get; init; }

    public string PathAndQuery => Path + Query;

    public override string ToString() => nameof(ResumedPost);
}

/// <summary>
/// The memory of the posts that wait for a proof (see <see cref="ResumedPost"/>). Whose they are: a post is bound to the id of the session (never the cookie value) and a second session, or a person who signs in again, finds nothing. How it is found:
/// by a random id of 128 bits from <see cref="RandomNumberGenerator"/>, which only the redirect to the confirm page carries; a wrong or foreign id does nothing and does not use the post up. How long: five minutes (the life of a proof), taken once.
/// How much: three per session (the oldest of that session goes) and 200 in all, so a caller cannot grow the memory by repeating posts; when the memory is full of live entries the post is simply not kept and the person presses again.
/// </summary>
internal sealed class ResumeMemory(TimeProvider? clock = null)
{
    internal static readonly TimeSpan Life = TimeSpan.FromMinutes(5);
    internal const int MaxPerSession = 3, MaxEntries = 200, IdLength = 22;

    private readonly object _lock = new();
    private readonly Dictionary<string, (ResumedPost Post, long Seq)> _kept = new(StringComparer.Ordinal);
    private long _seq;

    private DateTimeOffset Now => (clock ?? TimeProvider.System).GetUtcNow();

    /// <summary>The life of an entry made now.</summary>
    public DateTimeOffset UntilFromNow() => Now + Life;

    /// <summary>Keeps the post and returns the id to carry to the confirm page; null when the memory is full of live entries.</summary>
    public string? Keep(ResumedPost post)
    {
        var id = NewId();
        lock (_lock)
        {
            var now = Now;
            if (_kept.Count >= MaxEntries) Purge(now);
            if (_kept.Count >= MaxEntries) return null;
            var mine = _kept.Where(e => e.Value.Post.Session == post.Session).OrderBy(e => e.Value.Seq).Select(e => e.Key).ToList();
            for (var i = 0; i <= mine.Count - MaxPerSession; i++) _kept.Remove(mine[i]);
            _kept[id] = (post, ++_seq);
        }
        return id;
    }

    /// <summary>The post of this session under this id, once; null when there is none, it is too old, or the id belongs to another session (which leaves it where it is).</summary>
    public ResumedPost? Take(Guid session, string? id)
    {
        if (!IsId(id)) return null;
        lock (_lock)
        {
            if (!_kept.TryGetValue(id!, out var entry) || entry.Post.Session != session) return null;
            var post = entry.Post;
            _kept.Remove(id!);
            return post.Until > Now ? post : null;
        }
    }

    /// <summary>Whether this session still has a post under this id; takes nothing.</summary>
    public bool Exists(Guid session, string? id)
    {
        if (!IsId(id)) return false;
        lock (_lock) return _kept.TryGetValue(id!, out var entry) && entry.Post.Session == session && entry.Post.Until > Now;
    }

    internal int Count { get { lock (_lock) return _kept.Count; } }

    private void Purge(DateTimeOffset now)
    {
        foreach (var key in _kept.Where(e => e.Value.Post.Until <= now).Select(e => e.Key).ToList()) _kept.Remove(key);
    }

    /// <summary>An id is exactly what <see cref="NewId"/> makes: 22 characters of base64url. Anything else is not looked up.</summary>
    internal static bool IsId(string? id)
    {
        if (id is null || id.Length != IdLength) return false;
        foreach (var c in id) if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) return false;
        return true;
    }

    private static string NewId() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
