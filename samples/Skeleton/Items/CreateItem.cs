using Base.Core;
using Base.Service;

namespace Skeleton.Items;

public sealed record NewItem(string Title, string Note);

/// <summary>
/// Writes one entry of the person (one call, one transaction). The input checks itself before anything is asked of the database: the title is
/// required and at most 200 long, the note is optional and at most 4000 long. The statement names the owner (DATA-03).
/// </summary>
public sealed class CreateItem : Service<NewItem, Guid>
{
    public override ServiceInfo Info => new(Op.Write, "items.write");

    private static (NewItem Clean, Validator Check) Clean(NewItem input)
    {
        var v = new Validator();
        return (new NewItem(v.Text("title", input.Title, 200), v.OptionalText("note", input.Note, 4000, multiline: true)), v);
    }

    protected override Error? Validate(NewItem input) => Clean(input).Check.Error;

    protected override async ValueTask<Result<Guid>> Run(Call<NewItem> c)
    {
        var (item, _) = Clean(c.In);
        var id = Ids.New();
        await c.Tx.ExecAsync("insert into sk_items (id, user_id, title, note) values ($1, $2, $3, $4)", c.Ct, id, c.UserId, item.Title, item.Note);
        return id;
    }
}
