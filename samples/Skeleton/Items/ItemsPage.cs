using Base.Core;
using Base.Ui;
using Base.Web.Door;

namespace Skeleton.Items;

/// <summary>
/// The list of the start app, as a page: the frame is a small tree, the rows are streamed by the table. A person who may write sees the form of a new
/// entry above the list; it is posted to this page, which answers with a redirect to itself and a hint, or shows the form again with its errors.
/// </summary>
[Page("/", "items.read")]
public sealed class ItemsPage(ReadItems read, CreateItem create) : Page
{
    private Page<ItemRow> _items = new([], null);
    private bool _canWrite;

    private static readonly Column<ItemRow>[] Columns =
    [
        new("items.col.title", static (ref Html h, ItemRow r) => h.Text(r.Title)),
        new("items.col.note", static (ref Html h, ItemRow r) => h.Text(r.Note)),
        new("items.col.done", static (ref Html h, ItemRow r) => h.T(r.Done ? "items.yes" : "items.no")),
        new("items.col.created", static (ref Html h, ItemRow r) => h.Moment(r.CreatedAt)),
    ];

    public override async ValueTask Load(PageContext c)
    {
        _canWrite = c.Allows("items.write");
        var after = Cursor.TryDecode(c.Query("after"), out var id) ? id : ReadItems.Start;
        var result = await c.Run(read, new ItemsQuery(after, PageRequest.DefaultLimit));
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _items = result.Value;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var result = await c.Run(create, new NewItem(form.Get("title"), form.Get("note")));
        return result.Ok ? PageResult.Redirect("/", "hint.saved") : PageResult.From(result.Error!);
    }

    public override void Define(PageBody page)
    {
        page.Title("items.title")
            .Add(new El(Tag.Div, new El(Tag.Div, new El(Tag.H1, new T("items.title")).Class("page-title")).Class("page-head-text"), new SignOutButton()).Class("page-head"));
        if (_canWrite)
            page.Add(new El(Tag.Section,
                new El(Tag.Div, new El(Tag.H2, new T("items.new")).Class("card-title")).Class("card-head"),
                new Form("/",
                    new FormControl("title", "items.col.title", Form, maxLength: 200),
                    new FormControl("note", "items.col.note", Form, ControlKind.Multiline, maxLength: 4000),
                    new El(Tag.Div, new Button("items.add")).Class("form-actions"))).Class("card"));
        page.Add(new Table<ItemRow>(_items.Items, Columns, "items.empty"));
        if (_items.Next is { } next)
            page.Add(new El(Tag.P, new El(Tag.A, new T("items.next")).Class("btn").Class("primary").Set(Attr.Href, "?after=" + next)));
    }
}
