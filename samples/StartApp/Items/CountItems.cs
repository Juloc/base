using Base.Core;
using Base.Service;
using Base.Ui;

namespace StartApp.Items;

/// <summary>How many entries the person has: open, done and all.</summary>
public sealed record ItemCounts(int Open, int Done, int All);

/// <summary>
/// The numbers above the list. Counting is exactly what a list must not do in its own request (LIST-01), so this is a call of its own, made by <see cref="ItemCountsPart"/> after the page has been sent.
/// One statement; it names the owner (DATA-03).
/// </summary>
public sealed class CountItems : Service<None, ItemCounts>
{
    public override ServiceInfo Info => new(Op.Read, "items.read");

    protected override async ValueTask<Result<ItemCounts>> Run(Call<None> c)
    {
        var rows = await c.Sql.QueryAsync(
            "select count(*) filter (where not done)::int, count(*) filter (where done)::int, count(*)::int from sk_items where user_id = $1",
            static r => new ItemCounts(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2)), c.Ct, c.UserId);
        return rows[0];
    }
}

/// <summary>
/// The three number boxes of the list (open, done, all), as a part that arrives after the page (<see cref="Deferred"/>): a call of its own and a trip of its own, so the page itself keeps its two trips.
/// Two of the boxes lead to the list as the filter shows it.
/// </summary>
[Part("/items/counts", "items.read")]
public sealed class ItemCountsPart(CountItems count) : Part
{
    private ItemCounts _counts = new(0, 0, 0);

    public override string? TitleKey => "items.counts";

    public override async ValueTask Load(PageContext c)
    {
        var result = await c.Run(count, default);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _counts = result.Value;
    }

    public override IComponent Define() =>
        new NumberStrip("items.counts",
            new NumberBox(Ic.Clock, _counts.Open, "items.state.open", "/?open=1"),
            new NumberBox(Ic.Check, _counts.Done, "items.state.done"),
            new NumberBox(Ic.List, _counts.All, "items.filter.all", "/"));
}
