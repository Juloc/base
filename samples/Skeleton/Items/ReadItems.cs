using Base.Core;
using Base.Service;
using Npgsql;

namespace Skeleton.Items;

public sealed record ItemsQuery(Guid After, int Limit);

public sealed record ItemRow(Guid Id, string Title, string Note, bool Done, DateTimeOffset CreatedAt);

/// <summary>
/// One bounded page of a person's items, newest first, by cursor (LIST-01): the rows after the last one seen, one more than asked, so the page knows
/// whether there is a next one. Never a count. The statement names the owner (DATA-03).
/// </summary>
public sealed class ReadItems : Service<ItemsQuery, Page<ItemRow>>
{
    /// <summary>The start of the list: after the largest id there is none.</summary>
    public static readonly Guid Start = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");

    public override ServiceInfo Info => new(Op.Read, "items.read");

    private static ItemRow Row(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetBoolean(3), r.GetFieldValue<DateTimeOffset>(4));

    protected override async ValueTask<Result<Page<ItemRow>>> Run(Call<ItemsQuery> c)
    {
        var rows = await c.Sql.QueryAsync(
            "select id, title, note, done, created_at from sk_items where user_id = $1 and id < $2 order by id desc limit $3",
            Row, c.Ct, c.UserId, c.In.After, c.In.Limit + 1);
        return Page<ItemRow>.From(rows, c.In.Limit, r => Cursor.Encode(r.Id));
    }
}
