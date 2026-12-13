using Base.Accounts;
using Base.Core;
using Base.Service;
using Base.Ui;

namespace Base.Web.Files;

// The services of the share links of the files an app reaches by place and path (FILE-07, decision 687). The three of the person name the person: the id of the caller, never an input (DATA-03); the two public ones are what the public page and the public door ask, and read the file AS THE MAKER
// of the link. None of them is a tool: a link hands a file to anybody who has the address, so it is a step the person takes and confirms themselves (TOOL-04).

/// <summary>Marks a service that exists only for an app that sets <see cref="PathFilesOptions.Share"/>: its address is not mapped otherwise.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class OnlyWithPathShareAttribute : Attribute;

/// <summary>How a new link is made: the place and the path of the file and for how many days (1, 7 or 30).</summary>
public sealed record PathLinkInput(string? Place, string? Path, int Days);

/// <summary>Which links to list: of one path when a path is given (with its place), otherwise all of the person's live links, or those of one place.</summary>
public sealed record PathLinkQuery(string? Place, string? Path);

/// <summary>The link to take back (the <c>{id}</c> of its address).</summary>
public sealed record PathLinkRef(Guid Id);

/// <summary>The answer of a new link: its id, the address path with the token (<c>/s/&lt;token&gt;</c>, shown ONCE, never stored) and when it expires.</summary>
public sealed record NewPathLink(Guid Id, string Url, DateTimeOffset Expires);

/// <summary>What the public page of a link shows: the name, the size, whether it is a picture and until when the link works. Never the place, the path or the person.</summary>
public sealed record PathShareView(string Name, long Size, bool Picture, DateTimeOffset Expires);

/// <summary>The public door asks for the bytes of a link; <see cref="Inline"/> is honoured for a picture only.</summary>
public sealed record PathShareOpen(string? Token, bool Inline);

/// <summary>How many bytes of the links of ONE maker may be on their way at once: a stranger cannot take all of the maker's own transfers (FILE-07).</summary>
internal sealed class PathShareStreams
{
    public const int Max = 6;

    private readonly PerPersonGate _gate = new();

    public IDisposable? TryEnter(Guid maker) => _gate.TryEnter(maker, Max);
}

/// <summary>The errors of the part, each with a text of the same name (<c>err.paths.*</c>). A refusal of a public door is never one of these but the one 404.</summary>
internal static class PathErrors
{
    public static Error NotFound() => Error.NotFound("paths.not_found", "This file is not there.");

    public static Error TooManyLinks() => Error.Conflict("paths.too_many_links", "This file already has the most links it may have.");

    public static Error Place() => new(ErrorKind.Invalid, "paths.place", "This place cannot be used.", new Dictionary<string, string> { ["place"] = Validator.NotValid });
}

/// <summary>
/// Makes a share link for ONE file an app reaches by place and path (FILE-07): the person must be able to read it now (the app answers <see cref="IPathFiles.StatAsync"/> as <see cref="PathUse.Share"/>: a file, in a place the app lets be shared), the place and the path are checked by the
/// base first (<see cref="PathRules"/>), one, seven or thirty days, at most 20 live links per path (the count and the insert are one statement under a lock, so links made together cannot pass it). It hands a file to anybody who has the address, so it asks for a fresh proof like every
/// share (AUTH-15, <see cref="CreateFileLink.Purpose"/>; the input is checked BEFORE the proof is asked). The token is 256 random bits made by the base and comes back ONCE; only its hash is stored, and the history (<c>path.link.created</c>) names the place, the days and the path, never the token (FILE-04).
/// The app is told afterwards (<see cref="IPathFiles.LinkChangedAsync"/>) so it can write its own history; what it does there never undoes the link.
/// </summary>
[NoTool("a public link hands a file out: a step the person takes and confirms themselves")]
[OnlyWithPathShare]
[ServiceEndpoint("POST", PathFilePaths.Links)]
internal sealed class CreatePathLink(PathApp app, TimeProvider clock, AuditStore audit) : Service<PathLinkInput, NewPathLink>
{
    public override ServiceInfo Info => new(Op.Write, Permissions.Session) { StepUp = CreateFileLink.Purpose };

    protected override Error? Validate(PathLinkInput i)
    {
        if (PathRules.Place(i.Place) is null) return PathErrors.Place();
        var v = new Validator();
        if (PathRules.Normalize(i.Path) is null) v.Fail("path", Validator.NotValid);
        if (!PathLinks.DaysOk(i.Days)) v.Fail("days", Validator.OutOfRange);
        return v.Error;
    }

    protected override async ValueTask<Result<NewPathLink>> Run(Call<PathLinkInput> c)
    {
        var place = PathRules.Place(c.In.Place)!;
        var path = PathRules.Normalize(c.In.Path)!;
        if (await app.StatAsync(c.UserId, place, path, PathUse.Share, c.Ct) is not { } entry) return PathErrors.NotFound();
        var now = clock.GetUtcNow();
        var expires = now.AddDays(c.In.Days);
        var (token, hash) = FileRules.NewToken();
        var id = Guid.NewGuid();
        if (!await PathLinks.AddAsync(c.Tx, c.UserId, place, path, id, hash, entry.Size, entry.Modified, now, expires, c.Ct)) return PathErrors.TooManyLinks();
        await audit.AddAsync(c.Tx, c.Caller.Name, "path.link.created", c.Client.Ip, $"place={place} days={c.In.Days} path={path}", c.Ct);
        await app.LinkChangedAsync(c.UserId, place, path, made: true, c.In.Days, c.Ct);
        return new NewPathLink(id, PathFilePaths.Share(token), expires);
    }
}

/// <summary>
/// The live links of the person, newest first: of one path when a path is given (as the link dialog asks), otherwise ALL of the person's links (or those of one place), each with its place, path, expiry and downloads. The address is never in the list (only the hash of the token is stored);
/// another person's links are never in it.
/// </summary>
[NoTool("the links are the person's own")]
[OnlyWithPathShare]
[ServiceEndpoint("GET", PathFilePaths.Links)]
internal sealed class ListPathLinks(TimeProvider clock) : Service<PathLinkQuery, IReadOnlyList<PathLinkView>>
{
    public override ServiceInfo Info => new(Op.Read, Permissions.Session);

    protected override Error? Validate(PathLinkQuery i)
    {
        var v = new Validator();
        if (!string.IsNullOrEmpty(i.Place) && PathRules.Place(i.Place) is null) v.Fail("place", Validator.NotValid);
        if (!string.IsNullOrEmpty(i.Path))
        {
            if (string.IsNullOrEmpty(i.Place)) v.Fail("place", Validator.Required);
            if (PathRules.Normalize(i.Path) is null) v.Fail("path", Validator.NotValid);
        }
        return v.Error;
    }

    protected override async ValueTask<Result<IReadOnlyList<PathLinkView>>> Run(Call<PathLinkQuery> c) =>
        string.IsNullOrEmpty(c.In.Path)
            ? await PathLinks.ListAllAsync(c.Sql, c.UserId, string.IsNullOrEmpty(c.In.Place) ? null : c.In.Place, clock.GetUtcNow(), c.Ct)
            : await PathLinks.ListAsync(c.Sql, c.UserId, c.In.Place!, PathRules.Normalize(c.In.Path)!, clock.GetUtcNow(), c.Ct);
}

/// <summary>Takes a link of the person back: it stops opening at once, and the history says so (<c>path.link.revoked</c>: the place and the path, never the token). Another person's link, and one that is not there, are the same "not found". Asks for the same proof as making one.</summary>
[NoTool("taking a link back is the person's own step")]
[OnlyWithPathShare]
[ServiceEndpoint("DELETE", PathFilePaths.LinkOne)]
internal sealed class DeletePathLink(PathApp app, AuditStore audit) : Service<PathLinkRef, None>
{
    public override ServiceInfo Info => new(Op.Write, Permissions.Session) { StepUp = CreateFileLink.Purpose };

    protected override Error? Validate(PathLinkRef i) => i.Id == Guid.Empty ? Error.Invalid("invalid", "Some fields are not valid.") : null;

    protected override async ValueTask<Result<None>> Run(Call<PathLinkRef> c)
    {
        if (await PathLinks.DeleteAsync(c.Tx, c.UserId, c.In.Id, c.Ct) is not { } gone) return PathErrors.NotFound();
        await audit.AddAsync(c.Tx, c.Caller.Name, "path.link.revoked", c.Client.Ip, $"place={gone.Place} path={gone.Path}", c.Ct);
        await app.LinkChangedAsync(c.UserId, gone.Place, gone.Path, made: false, 0, c.Ct);
        return new None();
    }
}

/// <summary>What the two public services share: the guessing budget of an address and the one way a link is turned into a file, AS ITS MAKER.</summary>
internal static class PathShares
{
    /// <summary>As the public door of FILE-04: every request of an address counts against 60 a minute, a miss against 10 more, so guessing is slow and an owner's real link is never in the way.</summary>
    public const int PerMinute = 60, MissesPerMinute = 10;

    public const string Bucket = "plink", MissBucket = "plink-miss";

    /// <summary>The answer 429, or null while the address is within its budget (the request is counted).</summary>
    public static Error? Gate(RateLimit limit, string address) => limit.Allow(Bucket, address, PerMinute, out var wait) ? null : Error.TooMany(wait);

    /// <summary>The ONE answer of every refusal (unknown, expired, taken back, moved, deleted, no longer readable, changed, a blocked maker, no app): the base's 404; a guesser who misses too often is told to wait.</summary>
    public static Error Miss(RateLimit limit, string address) => limit.Allow(MissBucket, address, MissesPerMinute, out var slow) ? Error.NotFound() : Error.TooMany(slow);

    /// <summary>
    /// The link's file opened AS ITS MAKER, or nothing for anything that is not that file now: the app must still show it as a file the maker may share, with the size and the time stored when the link was made (a link shares THAT content, not whatever is there later), and the stream it opens
    /// must have that length and that time (both come from the stream that is handed out, read from the opened handle, never from the earlier look: the file may change between the look and the open). At most <see cref="PathShareStreams.Max"/> are open per maker: <c>Busy</c> says the maker has no place left. The caller disposes the stream and the place.
    /// </summary>
    public static async Task<(PathStream? Stream, IDisposable? Place, bool Busy)> OpenAsync(PathApp app, PathShareStreams streams, PathLinkRow link, CancellationToken ct)
    {
        if (PathRules.Place(link.PlaceId) != link.PlaceId || PathRules.Normalize(link.Path) != link.Path) return (null, null, false);
        if (await app.StatAsync(link.UserId, link.PlaceId, link.Path, PathUse.Share, ct) is not { } entry) return (null, null, false);
        if (entry.Size != link.Size || PathLinks.Stamp(entry.Modified) != PathLinks.Stamp(link.Modified)) return (null, null, false);
        if (streams.TryEnter(link.UserId) is not { } place) return (null, null, true);
        PathStream? opened = null;
        try
        {
            opened = await app.OpenAsync(link.UserId, link.PlaceId, link.Path, PathUse.Share, ct);
            if (opened is null || opened.Length != link.Size || PathLinks.Stamp(opened.Modified) != PathLinks.Stamp(link.Modified)) return (null, null, false);
            var handed = opened;
            opened = null;
            var kept = place;
            place = null;
            return (handed, kept, false);
        }
        finally
        {
            if (opened is not null) await opened.DisposeAsync();
            place?.Dispose();
        }
    }

    /// <summary>The first bytes of the opened file and the picture type they say (png, jpeg, gif or webp), null for anything else: only such a picture may ever be shown inline (FILE-02).</summary>
    public static async Task<(byte[] Head, string? Picture)> SniffAsync(PathStream stream, CancellationToken ct)
    {
        var buffer = new byte[FileKinds.HeadBytes];
        var n = await stream.Stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
        var head = buffer[..n];
        var type = FileKinds.Sniff(head);
        return (head, FileKinds.IsImage(type) ? type : null);
    }
}

/// <summary>
/// What the public page of a link shows (FILE-07): the name, the size, whether it is a picture and until when it works. Public: no session, no caller. It counts no download (only the bytes count) and tells nothing about WHY a link does not open (<see cref="PathShares.Miss"/>). Reading as the maker means
/// the file must be there, a file, readable by the maker for sharing and unchanged since the link was made: an edited file, a file changed outside the app, a blocked maker end the link at once (the app also ends the links of what it removes or replaces).
/// </summary>
internal sealed class ReadPathShare(PathLinks links, PathApp app, PathShareStreams streams, RateLimit limit, TimeProvider clock) : Service<string, PathShareView>
{
    public override ServiceInfo Info => ServiceInfo.Public(Op.Execute);

    protected override async ValueTask<Result<PathShareView>> Run(Call<string> c)
    {
        var address = c.Client.Address ?? "";
        if (PathShares.Gate(limit, address) is { } wait) return wait;
        if (await links.FindAsync(c.In, clock.GetUtcNow(), c.Ct) is not { } link) return PathShares.Miss(limit, address);
        var (stream, place, busy) = await PathShares.OpenAsync(app, streams, link, c.Ct);
        if (busy) return Error.TooMany(5);
        if (stream is null) return PathShares.Miss(limit, address);
        try
        {
            var (_, picture) = await PathShares.SniffAsync(stream, c.Ct);
            return new PathShareView(PathRules.NameOf(link.Path), stream.Length, picture is not null, link.Expires);
        }
        catch (Exception e) when (e is not OperationCanceledException) { return PathShares.Miss(limit, address); }
        finally
        {
            await stream.DisposeAsync();
            place!.Dispose();
        }
    }
}

/// <summary>The bytes of a link on their way: the opened file, its place among the maker's six, the first bytes already read (the door sends them first) and the picture type when the person asked for inline and the bytes say a picture.</summary>
internal sealed class PathShareFile(PathStream stream, IDisposable place, string name, byte[] head, string? inlineType) : IAsyncDisposable
{
    public Stream Stream => stream.Stream;

    public long Length => stream.Length;

    public string Name => name;

    public byte[] Head => head;

    /// <summary>The type to show it as (one of the four pictures), or null: an attachment of unknown type.</summary>
    public string? InlineType => inlineType;

    public async ValueTask DisposeAsync()
    {
        try { await stream.DisposeAsync(); }
        finally { place.Dispose(); }
    }
}

/// <summary>
/// The bytes of a link, for the public file door: the same checks as <see cref="ReadPathShare"/>, then the request is counted and the file is handed to the door to stream. The door always sends an attachment; only a picture of the four types (by its bytes) may be shown inline, and only when asked.
/// At most <see cref="PathShareStreams.Max"/> streams at once per maker. Every refusal is the one 404.
/// </summary>
internal sealed class OpenPathShare(PathLinks links, PathApp app, PathShareStreams streams, RateLimit limit, TimeProvider clock) : Service<PathShareOpen, PathShareFile>
{
    public override ServiceInfo Info => ServiceInfo.Public(Op.Execute);

    protected override async ValueTask<Result<PathShareFile>> Run(Call<PathShareOpen> c)
    {
        var address = c.Client.Address ?? "";
        if (PathShares.Gate(limit, address) is { } wait) return wait;
        if (await links.FindAsync(c.In.Token, clock.GetUtcNow(), c.Ct) is not { } link) return PathShares.Miss(limit, address);
        var (stream, place, busy) = await PathShares.OpenAsync(app, streams, link, c.Ct);
        if (busy) return Error.TooMany(5);
        if (stream is null) return PathShares.Miss(limit, address);
        var handed = false;
        try
        {
            var (head, picture) = await PathShares.SniffAsync(stream, c.Ct);
            await links.CountAsync(link.Id, c.Ct);
            var file = new PathShareFile(stream, place!, PathRules.NameOf(link.Path), head, picture is not null && c.In.Inline ? picture : null);
            handed = true;
            return file;
        }
        catch (Exception e) when (e is not OperationCanceledException) { return PathShares.Miss(limit, address); }
        finally
        {
            if (!handed)
            {
                await stream.DisposeAsync();
                place!.Dispose();
            }
        }
    }
}
