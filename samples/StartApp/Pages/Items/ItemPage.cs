using Base.Ui;

namespace StartApp.Items;

/// <summary>
/// One entry: its note, its state and when it was made, with a way back to the list. A person who may write sees the edit icon, the question before deleting, and the button that ticks it off or opens it again
/// (a small form that posts). Another person's entry is 404. On a wide screen the list stands beside it and each scrolls on its own (<see cref="SplitView"/>, SHELL-05); on a phone the entry is its own page.
/// </summary>
[Page("/items/{id:guid}", "items.read")]
public sealed class ItemPage(ReadItem read, ReadItems readList) : Page
{
    private ItemRow _item = new(Guid.Empty, "", "", false, default);
    private IReadOnlyList<ItemRow> _others = [];
    private bool _canWrite;
    private string _here = "/";

    public override async ValueTask Load(PageContext c)
    {
        _canWrite = c.Allows("items.write");
        _here = c.Here;
        var result = await c.Run(read, c.RouteGuid("id") ?? Guid.Empty);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _item = result.Value;
        // the list beside the entry (a wide screen): the newest entries as the list shows them, not filtered by the person's setting
        var list = await c.Run(readList, new ItemsQuery(Limit: 50, OpenOnly: false));
        if (list.Ok) _others = list.Value.Items.Items;
    }

    private sealed class Facts(ItemRow item) : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Dl); h.Class("facts"u8);
            h.Open(Tag.Dt); h.T("items.col.state"); h.Close(Tag.Dt);
            h.Open(Tag.Dd); Badge.Write(ref h, ItemWords.State(item.Done), ItemWords.BadgeKind(item.Done)); h.Close(Tag.Dd);
            h.Open(Tag.Dt); h.T("items.created"); h.Close(Tag.Dt);
            h.Open(Tag.Dd); h.Moment(item.CreatedAt); h.Close(Tag.Dd);
            h.Close(Tag.Dl);
        }
    }

    public override void Define(PageBody page)
    {
        var id = _item.Id;
        page.TitleOf(_item.Title).Back("/");
        if (_canWrite) page.Action(new LinkButton($"/items/{id}/edit", "common.edit", ButtonKind.Quiet) { IconName = Ic.Edit, IconOnly = true });
        IComponent note = _item.Note.Length > 0 ? new El(Tag.P, new Text(_item.Note)).Class("pre") : new El(Tag.P, new T("items.no_note")).Class("muted");
        var parts = new List<IComponent> { new Card(null, note, new Facts(_item)) };
        if (_canWrite) parts.Add(Actions(id));
        var entries = _others.Select(i => new SplitItem("/items/" + i.Id, i.Title, Current: i.Id == id)).ToList();
        if (entries.All(i => !i.Current)) entries.Insert(0, new SplitItem("/items/" + id, _item.Title, Current: true));      // an entry older than the list shows is still in it
        page.Add(new SplitView("items.title", entries, new El(Tag.Div, [.. parts]).Class("stack")));
    }

    private IComponent Actions(Guid id)
    {
        var toggle = new Form($"/items/{id}/done", new HiddenField("next", _here), new HiddenField("done", _item.Done ? "0" : "1"),
            new Button(ItemWords.Toggle(_item.Done), _item.Done ? ButtonKind.Outline : ButtonKind.Primary) { IconName = _item.Done ? Ic.Refresh : Ic.Check }) { Layout = "" };
        return new El(Tag.Div, new LinkButton($"/items/{id}/delete", "common.delete", ButtonKind.QuietDanger) { IconName = Ic.Trash }, toggle).Class("cluster").Class("between");
    }
}
