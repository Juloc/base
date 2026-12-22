using Base.Core;
using Base.Service;

namespace StartApp.Items;

public sealed record QuickTick(bool Done);

public sealed record QuickAdd(string Text);

/// <summary>
/// The rows of the offline list of the start app (decision 908, flag <c>--offline-demo</c>): the person's own entries, oldest first. The version of a row is PostgreSQL's <c>xmin</c>, which changes with every update and needs no column.
/// </summary>
[NoTool("the rows of the offline list; ReadItems is the tool")]
public sealed class ReadQuickList : Service<None, IReadOnlyList<OfflineRow>>
{
    public override ServiceInfo Info => new(Op.Read, "items.read");

    protected override async ValueTask<Result<IReadOnlyList<OfflineRow>>> Run(Call<None> c) =>
        await c.Sql.QueryAsync("select id, title, note, done, xmin::text from sk_items where user_id = $1 and deleted_at is null order by created_at, id limit 500",
            static r => new OfflineRow(r.GetGuid(0).ToString("D"), r.GetString(1)) { Sub = r.GetString(2) is { Length: > 0 } note ? note : null, Done = r.GetBoolean(3), Version = r.GetString(4) }, c.Ct, c.UserId);
}

/// <summary>A tick or an un-tick of the offline list, by the ready rule: it sets a state, a newer change of somebody else stays. The statements name the owner (DATA-03).</summary>
[NoTool("the tick of the offline list; SetItemDone is the tool")]
public sealed class TickQuickList : Service<OfflineInput<QuickTick>, OfflineAnswer>
{
    public override ServiceInfo Info => new(Op.Write, "items.write");

    protected override async ValueTask<Result<OfflineAnswer>> Run(Call<OfflineInput<QuickTick>> c)
    {
        if (!Guid.TryParse(c.In.Call.Row, out var id)) return OfflineAnswer.Dropped("gone");
        var rows = await c.Tx.QueryAsync("select done from sk_items where id = $1 and user_id = $2 and deleted_at is null for update", static r => r.GetBoolean(0), c.Ct, id, c.UserId);
        if (rows.Count != 1) return OfflineAnswer.Dropped("gone");
        var decided = OfflineTick.Decide(rows[0], c.In.Input.Done, c.In.Call.VersionMatches);
        if (decided == OfflineAnswer.Done) await c.Tx.ExecAsync("update sk_items set done = $3 where id = $1 and user_id = $2", c.Ct, id, c.UserId, c.In.Input.Done);
        return decided;
    }
}

/// <summary>A new line of the offline list. Its id is the action's, so it can be ticked before it was ever sent.</summary>
[NoTool("the add field of the offline list; CreateItem is the tool")]
public sealed class AddQuickList : Service<OfflineInput<QuickAdd>, OfflineAnswer>
{
    public override ServiceInfo Info => new(Op.Write, "items.write");

    protected override Error? Validate(OfflineInput<QuickAdd> input) => ItemInput.Clean(input.Input.Text ?? "", "").Check.Error;

    protected override async ValueTask<Result<OfflineAnswer>> Run(Call<OfflineInput<QuickAdd>> c)
    {
        var (title, _, _, _, _) = ItemInput.Clean(c.In.Input.Text, "");
        var written = await c.Tx.ExecAsync("insert into sk_items (id, user_id, title) values ($1, $2, $3) on conflict (id) do nothing", c.Ct, c.In.Call.Id, c.UserId, title);
        return written == 1 ? OfflineAnswer.Done : OfflineAnswer.Already;
    }
}
