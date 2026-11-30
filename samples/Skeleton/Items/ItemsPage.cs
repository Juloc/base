using Base.Core;
using Base.Ui;

namespace Skeleton.Items;

/// <summary>The list of the start app, as a page: the frame is a small tree, the rows are streamed by the table.</summary>
[Page("/", "items.read")]
public sealed class ItemsPage(ReadItems read) : Page
{
    private Page<ItemRow> _items = new([], null);

    private static readonly Column<ItemRow>[] Columns =
    [
        new("items.col.title", static (ref Html h, ItemRow r) => h.Text(r.Title)),
        new("items.col.note", static (ref Html h, ItemRow r) => h.Text(r.Note)),
        new("items.col.done", static (ref Html h, ItemRow r) => h.T(r.Done ? "items.yes" : "items.no")),
        new("items.col.created", static (ref Html h, ItemRow r) => h.Moment(r.CreatedAt)),
    ];

    public override async ValueTask Load(PageContext c)
    {
        var after = Cursor.TryDecode(c.Query("after"), out var id) ? id : ReadItems.Start;
        var result = await c.Run(read, new ItemsQuery(after, PageRequest.DefaultLimit));
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _items = result.Value;
    }

    public override void Define(PageBody page)
    {
        page.Title("items.title")
            .Add(new El(Tag.Div, new El(Tag.Div, new El(Tag.H1, new T("items.title")).Class("page-title")).Class("page-head-text")).Class("page-head"))
            .Add(new Table<ItemRow>(_items.Items, Columns, "items.empty"));
        if (_items.Next is { } next)
            page.Add(new El(Tag.P, new El(Tag.A, new T("items.next")).Class("btn").Class("primary").Set(Attr.Href, "?after=" + next)));
    }
}
