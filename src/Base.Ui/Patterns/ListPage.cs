namespace Base.Ui;

/// <summary>What the app says about one row of a <see cref="ListPage{T}"/>: the name, the one key fact, the state and the lead. Base lays them out in two lines (UI-23).</summary>
public sealed record RowSpec(string Name, string KeyFact, Badge? State, string Icon, string? Tone, string Href);

/// <summary>
/// SPIKE of the pattern "list" (plan of the UI layer, step 6): the app gives the items, a row spec, the search and filters and the address of the new item; base fixes the title bar with ONE main action (UI-30), the toolbar (UI-20),
/// two-line rows (UI-23), the empty state and the paging. Made only of <see cref="ActionBar"/>, <see cref="Toolbar"/>, <see cref="Chips"/>, <see cref="Card"/>, <see cref="RowList"/>, <see cref="ListRow"/>, <see cref="EmptyState"/> and <see cref="Pager"/>.
/// </summary>
public sealed class ListPage<T>(IReadOnlyList<T> items, Func<T, RowSpec> row, string searchAction, string newHref, string newKey) : IComponent, IPatternBar
{
    public ActionBar Bar { get; } = new(null, null, new LinkButton(newHref, newKey, ButtonKind.Primary) { IconName = Ic.Plus, Dialog = true });
    public bool BarMoved { private get; set; }

    public string SearchLabelKey { get; init; } = "common.search";
    public string SearchValue { get; init; } = "";
    public Chip[] Filters { get; init; } = [];
    public string FiltersLabelKey { get; init; } = "common.search";
    public string EmptyIcon { get; init; } = Ic.Bookmark;
    public string EmptyTitleKey { get; init; } = "common.search";
    public string? EmptyTextKey { get; init; }
    public string? NextHref { get; init; }

    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("stack"u8);
        // the one main action stands in the top bar of the shell (UI-30); without the shell it is written here
        if (!BarMoved) Bar.Write(ref h);
        if (items.Count == 0) new EmptyState(EmptyIcon, EmptyTitleKey, EmptyTextKey, newHref, newKey) { Dialog = true }.Write(ref h);
        else
        {
            var bar = new El(Tag.Div,
                new Toolbar(SearchLabelKey, searchAction) { SearchValue = SearchValue, SearchPlaceholderKey = SearchLabelKey },
                Filters.Length > 0 ? new Chips(FiltersLabelKey, Filters) : new Text("")).Class("table-bar-head");
            var rows = new List<IComponent>(items.Count);
            foreach (var item in items)
            {
                var r = row(item);
                rows.Add(new ListRow(new Lead(r.Icon, r.Tone), new Text(r.Name), new Text(r.KeyFact), r.State is null ? [] : [r.State]) { Href = r.Href });
            }
            // the card of the explorer table: the bar in its head, the rows, the paging in its foot (the classes of Table with Explorer = true)
            new El(Tag.Div, new El(Tag.Div, bar).Class("table-bar"), new El(Tag.Div, new RowList(rows)).Class("pad"), NextHref is null ? new Text("") : new El(Tag.Div, new Pager(NextHref)).Class("table-foot")).Class("panel").Class("table-panel").Class("t-explorer").Write(ref h);
        }
        h.Close(Tag.Div);
    }
}
