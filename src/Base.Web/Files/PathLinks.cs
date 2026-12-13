using Base.Accounts;
using Base.Data;
using Npgsql;

namespace Base.Web.Files;

/// <summary>A live link in a list: never the token (only its hash is stored). <see cref="Place"/> and <see cref="Path"/> say which file it is for; <see cref="Name"/> is the last part of the path.</summary>
public sealed record PathLinkView(Guid Id, string Name, string Place, string Path, DateTimeOffset Created, DateTimeOffset Expires, int Downloads);

/// <summary>A live link as the store finds it by the hash of its token: the maker, the file and what the file was when the link was made.</summary>
public sealed record PathLinkRow(Guid Id, Guid UserId, string PlaceId, string Path, DateTimeOffset Expires, long Size, DateTimeOffset Modified);

/// <summary>
/// The share links of the files an app reaches by place and path (table <c>path_links</c>, migration 027, FILE-07, decision 687). A link belongs to the person who made it and every statement of the person names them (DATA-03); the one reach beyond that is
/// <see cref="FindAsync"/>, which the public door uses with the SHA-256 of a token, and <see cref="EndUnderAsync"/>, which the app calls when it removes or replaces a path. The token is made by <see cref="FileRules.NewToken"/> (256 random bits, base64url) and only its hash is stored (FILE-04).
/// An app registers nothing of this: the store is there in every app and is injected where the app removes or replaces entries.
/// </summary>
public sealed class PathLinks(NpgsqlDataSource db)
{
    /// <summary>A path has at most this many live links (FILE-07), as a file of the base has (FILE-04).</summary>
    public const int MaxPerPath = FileRules.MaxLinksPerFile;

    /// <summary>The days a link may live: one day, a week or a month.</summary>
    public static bool DaysOk(int days) => days is 1 or 7 or 30;

    private static PathLinkView ReadView(NpgsqlDataReader r) => new(r.GetGuid(0), PathRules.NameOf(r.GetString(2)), r.GetString(1), r.GetString(2), r.Time(3), r.Time(4), r.GetInt32(5));

    /// <summary>The live links (not expired) of the person for one path, newest first (on the request's read connection).</summary>
    public static ValueTask<List<PathLinkView>> ListAsync(SqlScope sql, Guid person, string place, string path, DateTimeOffset now, CancellationToken ct) =>
        sql.QueryAsync("select id, place_id, path, created_at, expires_at, downloads from path_links where user_id = $1 and place_id = $2 and path = $3 and expires_at > $4 order by created_at desc, id limit 100",
            ReadView, ct, person, place, path, now);

    /// <summary>All live links of the person (the list of "my links"), newest first, at most 500; <paramref name="place"/> narrows it to one place. Only the person's own: another person's links never appear.</summary>
    public static ValueTask<List<PathLinkView>> ListAllAsync(SqlScope sql, Guid person, string? place, DateTimeOffset now, CancellationToken ct) =>
        sql.QueryAsync("select id, place_id, path, created_at, expires_at, downloads from path_links where user_id = $1 and ($2::text is null or place_id = $2) and expires_at > $3 order by created_at desc, id limit 500",
            ReadView, ct, person, place, now);

    /// <summary>
    /// Makes a link unless the path has <see cref="MaxPerPath"/> live ones already; false then. The person's links of this path are taken under a lock of the transaction first, and the count and the insert are ONE statement, so two links made together cannot both pass the limit.
    /// Also removes this person's links that ran out more than a week ago.
    /// </summary>
    public static async ValueTask<bool> AddAsync(SqlTx tx, Guid person, string place, string path, Guid id, byte[] hash, long size, DateTimeOffset modified, DateTimeOffset now, DateTimeOffset expires, CancellationToken ct)
    {
        await tx.ExecAsync("select pg_advisory_xact_lock(hashtextextended('plink:' || $1::text || '|' || $2::text || '|' || $3::text, 0))", ct, person, place, path);
        await tx.ExecAsync("delete from path_links where user_id = $1 and expires_at < $2", ct, person, now.AddDays(-7));
        var made = await tx.QueryAsync("""
            insert into path_links (id, user_id, place_id, path, token_hash, created_at, expires_at, size, modified_at)
            select $1, $2, $3, $4, $5, $6, $7, $9, $10
            where (select count(*) from path_links where user_id = $2 and place_id = $3 and path = $4 and expires_at > $6) < $8
            returning id
            """, static r => r.GetGuid(0), ct, id, person, place, path, hash, now, expires, MaxPerPath, size, Stamp(modified));
        return made.Count == 1;
    }

    /// <summary>Takes a link of the person back; its place and path, null when the person has no such link (another person's link is no such link).</summary>
    public static async ValueTask<(string Place, string Path)?> DeleteAsync(SqlTx tx, Guid person, Guid id, CancellationToken ct)
    {
        var rows = await tx.QueryAsync("delete from path_links where id = $1 and user_id = $2 returning place_id, path", static r => (r.GetString(0), r.GetString(1)), ct, id, person);
        return rows.Count == 1 ? rows[0] : null;
    }

    /// <summary>
    /// The public door's question: the live link with this token, whose maker is still an active person. The token is shape-checked and hashed here; null for anything else, so nobody can tell why (FILE-04). Not counted: only the bytes count (<see cref="CountAsync"/>).
    /// </summary>
    public async Task<PathLinkRow?> FindAsync(string? token, DateTimeOffset now, CancellationToken ct)
    {
        if (!FileRules.TokenShape(token)) return null;
        var rows = await db.QueryAsync("""
            select l.id, l.user_id, l.place_id, l.path, l.expires_at, l.size, l.modified_at
            from path_links l join users u on u.id = l.user_id
            where l.token_hash = $1 and l.expires_at > $2 and u.state = 'active'
            """, static r => new PathLinkRow(r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.Time(4), r.GetInt64(5), r.Time(6)), ct, FileRules.HashOf(token!), now);
        return rows.Count == 1 ? rows[0] : null;
    }

    /// <summary>A time of a file as the database keeps it (whole microseconds, UTC), so what was stored and what the file system says now compare equal.</summary>
    public static DateTimeOffset Stamp(DateTimeOffset t) => new(t.UtcTicks / 10 * 10, TimeSpan.Zero);

    /// <summary>
    /// Ends every link of this place whose path is <paramref name="path"/> or lies below it, for ALL makers (a shared place is everybody's; in a place that is each person's own only the owner's links exist for these paths, <paramref name="owner"/> narrows to them because such a place is a different
    /// folder for each person). The wildcards of LIKE in the path are escaped, so a folder named <c>100%_done</c> ends its own links and no others; a path of <c>/</c> (or an empty one) is the whole place. The app calls it BEFORE a step that removes, renames, moves away or overwrites an entry (a new file at an old path
    /// is never handed out under an old link); what changes outside the app is caught by the size and the time the link keeps.
    /// </summary>
    public Task<int> EndUnderAsync(string place, string path, Guid? owner, CancellationToken ct)
    {
        var folder = path.TrimEnd('/');
        var below = folder.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "/%";
        return db.ExecAsync("delete from path_links where place_id = $1 and (path = $2 or path like $3 escape '\\') and ($4::uuid is null or user_id = $4)", ct, place, folder.Length == 0 ? "/" : folder, below, owner);
    }

    /// <summary>Counts one request of the bytes of a link (every request, a resumed one too).</summary>
    public Task CountAsync(Guid id, CancellationToken ct) => db.ExecAsync("update path_links set downloads = downloads + 1 where id = $1", ct, id);
}
