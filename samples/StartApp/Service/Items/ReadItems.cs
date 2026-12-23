using Base.Core;
using Base.Service;
using Npgsql;

namespace StartApp.Items;

/// <param name="After">The cursor of the previous page (its <c>next</c>): only entries after it. Null, or a text that is no cursor, is the start of the list.</param>
/// <param name="Limit">How many entries at most; kept between 1 and <see cref="PageRequest.MaxLimit"/>.</param>
/// <param name="Search">Part of a title, or null.</param>
/// <param name="OpenOnly">Only what is not done; null means the person's own setting <c>items.hideDone</c>.</param>
/// <param name="Sort">The column the list is in order of: <c>title</c>, <c>state</c> or <c>created</c>; anything else (or null) is <c>created</c>. Never put into the statement: it picks one of the statements below.</param>
/// <param name="Ascending">The way of the sort; the default is newest first.</param>
/// <param name="DoneOnly">Only what is done (wins over <paramref name="OpenOnly"/>).</param>
/// <param name="DueFrom">Only entries due on this day or later (an entry without a day is left out); null: no limit.</param>
/// <param name="DueTo">Only entries due on this day or before; null: no limit.</param>
/// <param name="OnlyDue">Only entries that have a due day.</param>
/// <param name="Created">Any of <c>week</c> (made this week), <c>month</c> (this month), <c>older</c> (before this month); null or empty: no limit. Other values are ignored.</param>
/// <param name="Skip">For a list with page numbers: the entries before the page asked for (not with <paramref name="After"/>). The answer then says how many there are (<see cref="ItemList.Total"/>); past the end it is the last page.</param>
public sealed record ItemsQuery(string? After = null, int Limit = PageRequest.DefaultLimit, string? Search = null, bool? OpenOnly = null, string? Sort = null, bool Ascending = false,
    bool DoneOnly = false, DateOnly? DueFrom = null, DateOnly? DueTo = null, bool OnlyDue = false, string[]? Created = null, long? Skip = null);

/// <param name="Due">The day the entry is due, or null (the timeline shows an entry on it).</param>
public sealed record ItemRow(Guid Id, string Title, string Note, bool Done, DateTimeOffset CreatedAt, DateOnly? Due = null);

/// <summary>The page of entries, and whether only the open ones were asked for (what the filter then shows as chosen). <paramref name="Total"/> is the number of entries of this search and filter, only for a page asked with <see cref="ItemsQuery.Skip"/>.</summary>
public sealed record ItemList(Page<ItemRow> Items, bool OpenOnly, long Total = 0);

/// <summary>
/// One bounded page of a person's items, newest first: by cursor (LIST-01: the rows after the last one seen, one more than asked, so the page knows whether there is a next one, never a count), or for the list with page
/// numbers by <see cref="ItemsQuery.Skip"/>, with the count in the same statement.
/// The search is in the title; "open only" is the question of the request or, without one, the person's own setting. All of it is ONE statement, so the page stays at two trips. The statement names
/// the owner (DATA-03).
/// </summary>
[Tool(Main = true)]
public sealed class ReadItems : Service<ItemsQuery, ItemList>
{
    public override ServiceInfo Info => new(Op.Read, "items.read");

    /// <summary>The sorts the list offers (<see cref="ItemsQuery.Sort"/>): the same keys as the columns of the list.</summary>
    public static readonly string[] Sorts = ["created", "title", "state"];

    // f always has one row (the filter), the join to the entries may find none: then the entry columns are null. The order of the list is a keyset (LIST-01): the sort column and then the id, so a cursor holds both and no row is
    // missed or shown twice. {0} is the test "after the cursor", {1} the order; both come from the fixed table below, never from the request. $2 is the sort value of the cursor (text), $6 its id, $7 whether this is the first page.
    private const string Sql = """
        with f as (select coalesce($5::boolean, (select value = 'true'::jsonb from user_settings where user_id = $1 and key = 'items.hideDone'), false) as open_only)
        select f.open_only, i.id, i.title, i.note, i.done, i.created_at, i.due
        from f left join lateral (
            select id, title, note, done, created_at, due from sk_items
            where user_id = $1 and deleted_at is null and ($7::boolean or {0}) and (not f.open_only or not done) and ($4::text is null or title ilike $4 escape '\')
              and (not $8::boolean or done) and ($9::date is null or due >= $9) and ($10::date is null or due <= $10) and (not $11::boolean or due is not null)
              and ($12::text[] is null or ('week' = any($12) and created_at >= date_trunc('week', now())) or ('month' = any($12) and created_at >= date_trunc('month', now())) or ('older' = any($12) and created_at < date_trunc('month', now())))
            order by {1} limit $3) i on true
        order by {2}
        """;

    // the same list by page number: how many there are, and the page asked for (the last one when it lies past the end). {0} is the order. $1 person, $2 rows of a page, $3 search, $4 open only, $5 done only,
    // $6 and $7 due, $8 only due, $9 created, $10 rows before. {1} is the list's filter, in the count and in the page
    private const string PagedSql = """
        with f as (select coalesce($4::boolean, (select value = 'true'::jsonb from user_settings where user_id = $1 and key = 'items.hideDone'), false) as open_only),
        t as (select count(*) as total from sk_items, f where {1})
        select f.open_only, i.id, i.title, i.note, i.done, i.created_at, i.due, t.total
        from f cross join t left join lateral (
            select id, title, note, done, created_at, due from sk_items where {1}
            order by {0} limit $2 offset greatest(0, least($10, (t.total - 1) / $2 * $2))) i on true
        order by {0}
        """;

    private const string PagedFilter = """
        user_id = $1 and deleted_at is null and (not f.open_only or not done) and ($3::text is null or title ilike $3 escape '\')
          and (not $5::boolean or done) and ($6::date is null or due >= $6) and ($7::date is null or due <= $7) and (not $8::boolean or due is not null)
          and ($9::text[] is null or ('week' = any($9) and created_at >= date_trunc('week', now())) or ('month' = any($9) and created_at >= date_trunc('month', now())) or ('older' = any($9) and created_at < date_trunc('month', now())))
        """;

    private static readonly Dictionary<(string Sort, bool Asc), string> Paged = MakePaged();

    private static Dictionary<(string, bool), string> MakePaged()
    {
        var all = new Dictionary<(string, bool), string>();
        foreach (var (sort, column) in new[] { ("created", "id"), ("title", "title"), ("state", "done") })
            foreach (var asc in new[] { true, false })
            {
                var dir = asc ? "asc" : "desc";
                all[(sort, asc)] = string.Format(PagedSql, sort == "created" ? $"id {dir}" : $"{column} {dir}, id {dir}", PagedFilter);
            }
        return all;
    }

    // the statement of each sort and way: the test after the cursor, the order inside, the order outside. The whole set is written here, so nothing of the request is part of a statement.
    private static readonly Dictionary<(string Sort, bool Asc), string> Statements = Make();

    private static Dictionary<(string, bool), string> Make()
    {
        var all = new Dictionary<(string, bool), string>();
        foreach (var (sort, column, outer) in new[] { ("created", "id", "i.id"), ("title", "title", "i.title"), ("state", "done", "i.done") })
            foreach (var asc in new[] { true, false })
            {
                var dir = asc ? "asc" : "desc";
                var op = asc ? ">" : "<";
                // the first page has no cursor: the value is then only a placeholder of the right type
                var after = sort == "created" ? $"id {op} $6::uuid" : $"({column}, id) {op} ($2::{(sort == "state" ? "boolean" : "text")}, $6::uuid)";
                var order = sort == "created" ? $"id {dir}" : $"{column} {dir}, id {dir}";
                var orderOuter = sort == "created" ? $"i.id {dir}" : $"{outer} {dir}, i.id {dir}";
                all[(sort, asc)] = string.Format(Sql, after, order, orderOuter);
            }
        return all;
    }

    private static (bool OpenOnly, ItemRow? Item) Row(NpgsqlDataReader r) =>
        (r.GetBoolean(0), r.IsDBNull(1) ? null : new ItemRow(r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetBoolean(4), r.GetFieldValue<DateTimeOffset>(5), r.IsDBNull(6) ? null : r.GetFieldValue<DateOnly>(6)));

    /// <summary>The text between percent signs, with the signs of the pattern itself taken literally.</summary>
    private static string? Pattern(string? search) =>
        string.IsNullOrWhiteSpace(search) ? null : "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    private static readonly string[] CreatedChoices = ["week", "month", "older"];

    /// <summary>The creation filter as the statement takes it: only the known choices, null when none is left (no limit).</summary>
    private static string[]? Created(string[]? asked) => asked?.Where(a => CreatedChoices.Contains(a)).Distinct().ToArray() is { Length: > 0 } known ? known : null;

    /// <summary>The cursor of the row a page ends with: the sort value (none for the creation order, which is the id) and the id.</summary>
    private static string CursorOf(string sort, ItemRow r) => sort switch
    {
        "title" => Cursor.Encode(r.Title, r.Id.ToString("N")),
        "state" => Cursor.Encode(r.Done.ToString().ToLowerInvariant(), r.Id.ToString("N")),     // "true" or "false": what the statement casts back to a boolean
        _ => Cursor.Encode(r.Id),
    };

    private static bool TryAfter(string sort, string? after, out string value, out Guid id)
    {
        (value, id) = ("", Guid.Empty);
        if (sort == "created") return Cursor.TryDecode(after, out id);
        if (!Cursor.TryDecode(after, 2, out var parts) || !Guid.TryParseExact(parts[1], "N", out id)) return false;
        if (sort == "state" && parts[0] is not ("true" or "false")) return false;
        value = parts[0];
        return true;
    }

    protected override async ValueTask<Result<ItemList>> Run(Call<ItemsQuery> c)
    {
        var limit = Math.Clamp(c.In.Limit, 1, PageRequest.MaxLimit);          // a limit is never trusted (LIST-01)
        var sort = Sorts.Contains(c.In.Sort) ? c.In.Sort! : "created";        // a key that is not on the list is the creation order
        if (c.In.Skip is { } skip)
        {
            var page = await c.Sql.QueryAsync(Paged[(sort, c.In.Ascending)], static r => (Row: Row(r), Total: r.GetInt64(7)), c.Ct, c.UserId, limit, Pattern(c.In.Search), c.In.DoneOnly ? false : c.In.OpenOnly, c.In.DoneOnly, c.In.DueFrom, c.In.DueTo, c.In.OnlyDue, Created(c.In.Created), Math.Max(0, skip));
            var shown = new List<ItemRow>(page.Count);
            foreach (var (row, _) in page) if (row.Item is not null) shown.Add(row.Item);
            return new ItemList(new Page<ItemRow>(shown, null), page[0].Row.OpenOnly, page[0].Total);
        }
        var first = !TryAfter(sort, c.In.After, out var value, out var after);   // a text that is no cursor of this sort is the start of the list
        var rows = await c.Sql.QueryAsync(Statements[(sort, c.In.Ascending)], Row, c.Ct, c.UserId, value, limit + 1, Pattern(c.In.Search), c.In.DoneOnly ? false : c.In.OpenOnly, after, first, c.In.DoneOnly, c.In.DueFrom, c.In.DueTo, c.In.OnlyDue, Created(c.In.Created));
        var items = new List<ItemRow>(rows.Count);
        foreach (var (_, item) in rows) if (item is not null) items.Add(item);
        return new ItemList(Page<ItemRow>.From(items, limit, r => CursorOf(sort, r)), rows[0].OpenOnly);
    }
}
