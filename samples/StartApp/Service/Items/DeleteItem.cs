using Base.Core;
using Base.Service;

namespace StartApp.Items;

/// <summary>What <see cref="DeleteItem"/> would do with these arguments (F4, TOOL-03): the words of the action and the title of the entry, so whoever must approve sees which entry goes.</summary>
public sealed record DeletePreview(string Action, string Title);

/// <summary>Deletes an entry of the person for good. The statement names the owner (DATA-03). Dangerous, so it is never freed and always asks; the question carries <see cref="PreviewDeleteItem"/>, which says which entry it is.</summary>
[Tool(Main = true)]
public sealed class DeleteItem : Service<Guid, None>
{
    public override ServiceInfo Info => new(Op.Write, "items.write") { Danger = Danger.Dangerous, Preview = typeof(PreviewDeleteItem) };

    protected override async ValueTask<Result<None>> Run(Call<Guid> c)
    {
        var deleted = await c.Tx.ExecAsync("delete from sk_items where id = $1 and user_id = $2", c.Ct, c.In, c.UserId);
        return deleted == 1 ? new None() : Error.NotFound();
    }
}

/// <summary>Reads what <see cref="DeleteItem"/> would delete: the title of the person's own entry. A read; the tool door runs it when it refuses the delete for lack of an approval.</summary>
[NoTool("a preview is run by the tool door for the tool that names it, as part of its question")]
public sealed class PreviewDeleteItem : Service<Guid, DeletePreview>
{
    public override ServiceInfo Info => new(Op.Read, "items.write");

    protected override async ValueTask<Result<DeletePreview>> Run(Call<Guid> c)
    {
        var titles = await c.Sql.QueryAsync("select title from sk_items where id = $1 and user_id = $2", static r => r.GetString(0), c.Ct, c.In, c.UserId);
        return titles.Count == 1 ? new DeletePreview("delete this entry for good", titles[0]) : Error.NotFound();
    }
}
