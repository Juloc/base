using Base.Core;
using Base.Ui;

namespace StartApp.Items;

/// <summary>
/// The list of the start app, as an explorer table (decision 421): a search in the title and the choice "open only" in the bar of the card (a form that asks and links), the entries by cursor, newest first or in the order of the
/// header the person chose (plain links, <c>?sort=&amp;dir=</c>), the title of a row a link to its page, a tick that is a small form per row, the row's menu, choosing rows to delete; a click on a row opens the entry's own
/// page (decision 486, UI-22: no panel for details). The empty state offers the first step, "New entry" is in the action bar. The rows are streamed by the table.
/// </summary>
[Page("/", "items.read")]
public sealed class ItemsPage(ReadItems readList) : Page
{
    private ItemList _list = new(new Page<ItemRow>([], null), false);
    private string _query = "";
    private bool? _openParam;
    private bool _canWrite;
    private string _here = "/";
    private (string Key, bool Descending) _sort = ("created", true);
    private int _tableLook = 1;     // ?table=1|2|3 and ?filter=1|2|3: the look of the rows and header, and of the filter chips (temporary, until the owner picks one); 1 is the default
    private int _filterLook = 1;

    // the columns that sort: the keys are the ones of the service (ReadItems.Sorts); the page asks the table for them and the service whitelists them again
    private static readonly Column<ItemRow>[] Columns =
    [
        new("items.col.title", static (ref Html h, ItemRow r) => h.Text(r.Title)) { Link = static (ref Html h, ItemRow r) => h.SetUrl(Attr.Href, "/items/", r.Id), SortKey = "title" },
        // the state is a tag with an icon and a word in a column of its own, all of the same width (C2, A8); on a phone it stands in the second line under the title
        new("items.col.state", static (ref Html h, ItemRow r) => StateTag.Write(ref h, ItemWords.Tag(r.Done), ItemWords.State(r.Done))) { SortKey = "state", State = true },
        new("items.col.due", static (ref Html h, ItemRow r) => { if (r.Due is { } d) h.ShortDate(d); }) { From = ColumnFrom.M },
        new("items.col.created", static (ref Html h, ItemRow r) => h.Stamp(r.CreatedAt)) { From = ColumnFrom.L, PhoneHide = true, SortKey = "created" },     // only where the table itself is 1000 px wide; the phone's second line has the state and the day it is due
    ];

    public override async ValueTask Load(PageContext c)
    {
        _canWrite = c.Allows("items.write");
        _query = (c.Query("q") ?? "").Trim();
        if (_query.Length > 100) _query = _query[..100];
        _openParam = c.QueryFlag("open");
        _here = c.Here;
        _tableLook = c.Query("table") is "2" ? 2 : c.Query("table") is "3" ? 3 : 1;
        _filterLook = c.Query("filter") is "2" ? 2 : c.Query("filter") is "3" ? 3 : 1;
        _sort = TableSort.Parse(c.Query("sort"), c.Query("dir"), ReadItems.Sorts, "created", true);       // a column the list does not offer is the default
        var result = await c.Run(readList, new ItemsQuery(c.Query("after"), PageRequest.DefaultLimit, _query.Length == 0 ? null : _query, _openParam, _sort.Key, !_sort.Descending));
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _list = result.Value;
    }

    /// <summary>The address of this list with its search, filter and sort kept (and a cursor, for the next page). The sort of the table's own header links is added by the table, so a link to a sort leaves <paramref name="withSort"/> off.</summary>
    private string Address(bool? open, string? after, bool withSort = true) => Address(open, after, withSort, _tableLook, _filterLook);

    private string Address(bool? open, string? after, bool withSort, int table, int filter)
    {
        var parts = new List<string>(7);
        if (_query.Length > 0) parts.Add("q=" + Uri.EscapeDataString(_query));
        if (open is { } o) parts.Add("open=" + (o ? "1" : "0"));
        if (withSort && !_sort.Equals(("created", true))) parts.Add("sort=" + _sort.Key + "&dir=" + (_sort.Descending ? "desc" : "asc"));
        if (after is not null) parts.Add("after=" + after);
        if (table != 1) parts.Add("table=" + table.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (filter != 1) parts.Add("filter=" + filter.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return parts.Count == 0 ? "/" : "?" + string.Join('&', parts);
    }

    // a row opens the entry's own page (P2, decision 486); the row's other actions are in its "⋯"
    private static readonly TableMenu<ItemRow> RowMenuWrite = new(static r => r.Id,
        MenuItem.Post("items.tick", "/items/" + TableMenu<ItemRow>.IdMark + "/done", Ic.Check, false, ("done", "1"), ("next", TableMenu<ItemRow>.HereMark)),
        MenuItem.Link("common.edit", "/items/" + TableMenu<ItemRow>.IdMark + "/edit", Ic.Edit, dialog: true),
        MenuItem.Separator(),
        MenuItem.Post("common.delete", "/items/" + TableMenu<ItemRow>.IdMark + "/trash", Ic.Trash, true, ("next", TableMenu<ItemRow>.HereMark)));

    /// <summary>The switch of the two looks (temporary): "Table 1 | 2 | 3" and "Filter 1 | 2 | 3", each link keeps the search, the filter, the sort and the other look.</summary>
    private IComponent LookSwitch() =>
        new El(Tag.Div,
            new Chips("items.look.table", LookChip(1, true), LookChip(2, true), LookChip(3, true)) { ShowLabel = true },
            new Chips("items.look.filter", LookChip(1, false), LookChip(2, false), LookChip(3, false)) { ShowLabel = true }).Class("cluster");

    private Chip LookChip(int n, bool table) =>
        new(table ? Address(_openParam, null, true, n, _filterLook) : Address(_openParam, null, true, _tableLook, n), "items.look." + n.ToString(System.Globalization.CultureInfo.InvariantCulture), On: (table ? _tableLook : _filterLook) == n);

    private string EmptyText() { if (_canWrite) return "items.empty.text"; return "items.empty.read_only"; }

    public override void Define(PageBody page)
    {
        page.Title("items.title").Sub("items.sub");
        var filtered = _query.Length > 0 || _list.OpenOnly;
        // an empty list says what belongs here and offers the first step as a link (LIST-02); a person who may not write is told there is nothing yet, with no step to take
        IComponent empty = filtered
            ? new EmptyState(Ic.Search, "items.none.title", "items.none.text")
            : new EmptyState(Ic.Bookmark, "items.empty", EmptyText(), _canWrite ? "/items/new" : null, "items.new") { Dialog = true };
        var firstStepShown = !filtered && _list.Items.Items.Count == 0;
        var here = _here;
        // the numbers above the list arrive after the page: counting is what a list must not do in its own request. The numbers are one row of 80 px at every width, the label under the number (B2: text, no boxes, ItemsPage.css); the skeleton has the same height, so the list does not move when they arrive (SHELL-02, round 2b).
        // the numbers follow the live stream: a write says "counts" and the region asks the part again (LiveRegion), so another tab or device shows the new numbers without a reload
        page.Add(LookSwitch());
        page.Add(new LiveRegion("counts", "/items/counts", "/api/live/items", new Deferred("/items/counts", 80)));
        // the bar of the card: a search that asks (it keeps the filter the person chose on the page and the order of the list) and the choice "open only" as two chips (links)
        List<(string, string)> keep = [];
        if (_openParam is { } p) keep.Add(("open", p ? "1" : "0"));
        if (!_sort.Equals(("created", true))) { keep.Add(("sort", _sort.Key)); keep.Add(("dir", _sort.Descending ? "desc" : "asc")); }
        if (_tableLook != 1) keep.Add(("table", _tableLook.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        if (_filterLook != 1) keep.Add(("filter", _filterLook.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var bar = new El(Tag.Div,
            new Toolbar("items.search", "/") { SearchValue = _query, SearchPlaceholderKey = "items.search", Keep = keep },
            new Chips("items.filter", new Chip(Address(false, null), "items.filter.all", On: !_list.OpenOnly), new Chip(Address(true, null), "items.filter.open", On: _list.OpenOnly)) { ChipLook = _filterLook }).Class("table-bar-head");
        var shown = new El(Tag.Div, new Say("table.shown", ("n", _list.Items.Items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))), new Pager(_list.Items.Next is { } next ? Address(_openParam, next) : null)).Class("table-foot-row");
        var selection = _canWrite ? new TableSelection<ItemRow>("/items/bulk", "id", static (ref Html h, ItemRow r) => h.SetValue(Attr.Value, r.Id),
            new BulkAction("common.delete", "delete", Ic.Trash, ButtonKind.QuietDanger)) { Dialog = true } : null;
        page.Add(new Table<ItemRow>(_list.Items.Items, Columns, "items.empty")
        {
            LabelKey = "items.title",
            Explorer = true,
            TableLook = _tableLook,
            Key = "items",
            Head = bar,
            KeepHeadWhenEmpty = filtered,
            Foot = shown,
            Sort = new TableSort(_sort.Key, _sort.Descending, Address(_openParam, null, withSort: false)),
            // the row's menu, written once for all rows (script puts a "⋯" in every row and opens it on a right click or a long press; the title of a row is the way to the same actions without script)
            RowMenu = _canWrite ? RowMenuWrite : null,
            // several entries can be chosen and deleted together; only a person who may write is offered it
            Selection = selection,
            Empty = empty,
        });
        // "New entry" stands in the bar, except where the empty state already offers it as the first step
        if (_canWrite && !firstStepShown) page.Add(new ActionBar(null, null, new LinkButton("/items/import", "items.import", ButtonKind.Quiet) { IconName = Ic.Inbox }, new LinkButton("/items/new", "items.new", ButtonKind.Primary) { IconName = Ic.Plus, Dialog = true }) { Pill = true, InHeadWide = true, SelectionForm = selection!.FormId, SelectionActions = selection.PillActions() });
    }
}
