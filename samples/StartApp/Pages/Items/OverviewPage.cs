using System.Globalization;
using Base.Core;
using Base.Ui;
using Base.Web.Catalogue;
using Base.Web.Files;

namespace StartApp.Items;

/// <summary>
/// TEMPLATE: the overview of an app (docs/GUIDE.md, "Page templates"). Numbers first (each leads to the list as it shows them), then, side by side on a wide screen and one under the other on a phone
/// (<c>columns</c>), three charts with sample data and their selectors, the latest entries as rows that lead to their page, and a tile that leads to the files. Two reads, both the person's own: <see cref="ReadOverview"/>
/// (one statement) and <see cref="ReadItems"/> with a small limit (the same service as the list: nothing counted twice). To copy: replace the entries by what the app keeps, keep the shape.
/// Nothing here is slow enough for a <see cref="Deferred"/>; a number that is (a sum over a million rows) moves into a <see cref="Part"/> like <see cref="ItemCountsPart"/>.
/// </summary>
[Page("/overview", "items.read")]
public sealed class OverviewPage(ReadOverview read, ReadItems latest) : Page
{
    private const int LatestShown = 6;

    private Overview _overview = new(0, 0, 0, 0, []);
    private Func<string, string?> _query = _ => null;
    private IReadOnlyList<ItemRow> _latest = [];
    private int _look = 1;     // ?chart=1|2|3: the look of the three charts (Chart.Look): 1 set-in plot, 2 raised shapes, 3 soft gradients; 1 is the default (temporary, until the owner picks one)
    private static readonly string[] ChartIds = ["overview-visits", "overview-share", "overview-trend"];

    public override async ValueTask Load(PageContext c)
    {
        _query = k => c.Query(k);
        _look = c.Query("chart") is "2" ? 2 : c.Query("chart") is "3" ? 3 : 1;
        var overview = await c.Run(read, default);
        if (!overview.Ok) { c.Fail(overview.Error!); return; }
        _overview = overview.Value;
        // an empty search and no cursor: the newest few, whatever the person's own "open only" setting says (the overview shows everything that happened)
        var items = await c.Run(latest, new ItemsQuery(null, LatestShown, null, false));
        if (!items.Ok) { c.Fail(items.Error!); return; }
        _latest = items.Value.Items.Items;
    }

    private IComponent Numbers() =>
        new Card("overview.numbers", new NumberStrip("overview.numbers",
            new NumberBox(Ic.Clock, _overview.Open, "items.state.open", "/?open=1"),
            new NumberBox(Ic.Check, _overview.Done, "items.state.done"),
            new NumberBox(Ic.Plus, _overview.NewThisWeek, "overview.new_week"),
            new NumberBox(Ic.List, _overview.All, "items.filter.all", "/")));

    /// <summary>
    /// Three charts with sample data (12 months, 30 days or 7 days, five series, from the base's <see cref="ChartSample"/>): stacked bars, a donut and lines, each with its data selector under it (range and series as links; with script the chart is swapped in place).
    /// An app draws its own numbers here; the page reads the choice with <see cref="ChartPick"/> and gives it to the chart.
    /// </summary>
    private IComponent ChartCard(string id, string titleKey, ChartKind kind, int height)
    {
        var pick = ChartPick.Read(id, _query, ChartSample.Names.Count);
        var points = ChartSample.Points(pick.Range, pick.Active, ChartSample.Today);
        return new Chart(id, ChartSample.Series(pick.Active), points) { TitleKey = titleKey, Kind = kind, Height = height, Look = _look == 2 ? ChartLook.Raised : _look == 3 ? ChartLook.Soft : ChartLook.Set, Select = pick.Select("/overview", _look == 1 ? null : "chart=" + _look, ChartSample.Names) };
    }

    /// <summary>The address of this page with the look <paramref name="look"/> and what each chart's selector chose (<c>{id}-r</c>, <c>{id}-s</c>) kept.</summary>
    private string LookAddress(int look)
    {
        List<string> parts = [];
        if (look != 1) parts.Add("chart=" + look.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var id in ChartIds)
            foreach (var key in new[] { id + "-r", id + "-s" })
                if (_query(key) is { Length: > 0 } v) parts.Add(key + "=" + Uri.EscapeDataString(v));
        return parts.Count == 0 ? "/overview" : "/overview?" + string.Join('&', parts);
    }

    /// <summary>The switch of the look of the charts: three chips, "Look 1 | 2 | 3" (temporary).</summary>
    private IComponent LookSwitch() =>
        new Chips("overview.look", new Chip(LookAddress(1), "overview.look.1", On: _look == 1), new Chip(LookAddress(2), "overview.look.2", On: _look == 2), new Chip(LookAddress(3), "overview.look.3", On: _look == 3)) { ShowLabel = true };

    private IComponent Latest()
    {
        if (_latest.Count == 0) return new Card("overview.latest", new EmptyState(Ic.Bookmark, "items.empty"));
        var rows = _latest.Select(i => (IComponent)new ListRow(new Lead(i.Done ? Ic.Check : Ic.Clock, i.Done ? "ok" : null), new Text(i.Title), new Moment(i.CreatedAt),
            new Badge(ItemWords.State(i.Done), ItemWords.StateBadge(i.Done))) { Href = "/items/" + i.Id });
        return new Card("overview.latest", new RowList(rows) { Variant = ListVariant.Dense }) { Flush = true, Tall = true };
    }

    /// <summary>A link tile to a page of the base: the files of the person (decision 407). The row is the whole link.</summary>
    private static IComponent FilesTile() =>
        new Card("overview.files", new RowList(new ListRow(new Lead(Ic.Folder), new T("nav.files"), new T("overview.files_text"), new Icon(Ic.Right, "chev")) { Href = FilePaths.List })) { Flush = true, Wide = true };

    public override void Define(PageBody page)
    {
        page.Title("overview.title").Sub("overview.sub").Layout("columns");
        // a grid (decision 425): the numbers and the chart in the left column, the latest entries as high as both beside them, the link tile over the whole row
        page.Add(LookSwitch());
        page.Add(Numbers());
        page.Add(Latest());
        page.Add(ChartCard("overview-visits", "overview.chart_visits", ChartKind.BarsStacked, 240));
        page.Add(ChartCard("overview-share", "overview.chart_share", ChartKind.Donut, 220));
        page.Add(ChartCard("overview-trend", "overview.chart_trend", ChartKind.Lines, 240));
        page.Add(FilesTile());
    }
}
