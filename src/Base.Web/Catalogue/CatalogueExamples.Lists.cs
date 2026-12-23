using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>Long lists with made-up rows, served in parts: one that goes on by itself in an area (and a page with page numbers, in the sample pages).</summary>
internal static partial class CatalogueExamples
{
    internal const int LongTotal = 240, LongStep = 25;
    private static readonly string[] LongNames = ["Air the radiator", "Check an invoice", "Clean the windows", "Build a shelf", "Count the stock", "Sort the letters", "Water the plants", "File the papers", "Move a date", "Compare the list"];

    internal static ListRow LongRow(int number) =>
        new(new Lead(Ic.Folder), new Text(LongNames[number % LongNames.Length] + " " + number), new Text("Entry " + number + " of " + LongTotal)) { Href = "/base/catalog?only=long-list-in-an-area&entry=" + number, Id = "long-" + number };

    /// <summary>The rows after the first <paramref name="after"/>, as a part answers them: the items and the next pager.</summary>
    internal static IComponent LongRows(int after)
    {
        var rows = new List<IComponent>();
        for (var n = after + 1; n <= Math.Min(after + LongStep, LongTotal); n++) rows.Add(LongRow(n));
        rows.Add(LongPager(after + LongStep));
        return new El(Tag.Ul, [.. rows]).Class("list");
    }

    private static Pager LongPager(int shown) =>
        new(shown < LongTotal ? "/base/catalog?only=long-list-in-an-area&after=" + shown : null) { Part = shown < LongTotal ? "/base/catalog/long/rows?after=" + shown : null, Into = "long-area" };

    [Example("Parts with script", "Long list in an area", "A list in an area that scrolls by itself (an element with the class list-area, 400 px high). The pager loads against the area, not the window: rows come about 600 px ahead of the end, one load at a time, a row-high line says when they are on their way or could not be loaded, and with script no link is seen.", typeof(Pager))]
    private static IComponent LongAreaExample()
    {
        // show
        return new El(Tag.Div,
            new El(Tag.Ul, Enumerable.Range(1, LongStep).Select(n => (IComponent)LongRow(n)).ToArray()).Class("list").Set(Attr.Id, "long-area"),
            LongPager(LongStep)).Class("list-area");
        // end
    }
}

/// <summary>The next rows of the catalogue's long list.</summary>
[Part("/base/catalog/long/rows", Base.Service.Permissions.Session)]
internal sealed class CatalogueLongRowsPart : Part
{
    private int _after;

    public override ValueTask Load(PageContext c)
    {
        _after = Math.Clamp(c.QueryInt("after") ?? 0, 0, CatalogueExamples.LongTotal);
        return ValueTask.CompletedTask;
    }

    public override string? TitleKey => "catalog.title";

    public override IComponent Define() => CatalogueExamples.LongRows(_after);
}

/// <summary>A sample page for the long list of a <see cref="ListPage{T}"/>: made-up rows after a cursor, which go on by scrolling the page.</summary>
[Page("/base/catalog/long-list", Base.Service.Permissions.Session)]
internal sealed class CatalogueLongListPage : ListPage<int>
{
    private int _after;

    public override ValueTask Load(PageContext c)
    {
        _after = Math.Clamp(c.QueryInt("after") ?? 0, 0, CatalogueExamples.LongTotal);
        return ValueTask.CompletedTask;
    }

    protected override ListSpec<int> Spec()
    {
        var shown = Math.Min(_after + CatalogueExamples.LongStep, CatalogueExamples.LongTotal);
        return new()
        {
            TitleKey = "catalog.title",
            Items = [.. Enumerable.Range(_after + 1, shown - _after)],
            Rows = new() { Name = static n => "Entry " + n, Href = static n => "/base/catalog?only=long-list-in-an-area&entry=" + n },
            Next = shown < CatalogueExamples.LongTotal ? "/base/catalog/long-list?after=" + shown : null,
        };
    }
}

/// <summary>A sample page for a long <see cref="SplitList"/> beside an entry (from 1280 px): its rows go on by scrolling its own side.</summary>
[Page("/base/catalog/long-split", Base.Service.Permissions.Session)]
internal sealed class CatalogueLongSplitPage : Page
{
    private int _after, _entry;

    public override ValueTask Load(PageContext c)
    {
        _after = Math.Clamp(c.QueryInt("after") ?? 0, 0, CatalogueExamples.LongTotal);
        _entry = Math.Clamp(c.QueryInt("entry") ?? 0, 0, CatalogueExamples.LongTotal);
        return ValueTask.CompletedTask;
    }

    public override void Define(PageBody page)
    {
        page.Title("catalog.title");
        var shown = Math.Min(_after + CatalogueExamples.LongStep, CatalogueExamples.LongTotal);
        var rows = Enumerable.Range(_after + 1, shown - _after).Select(n => new SplitRow("s" + n, "/base/catalog/long-split?entry=" + n, "Entry " + n, "Mon") { Current = n == _entry });
        page.Add(new SplitView(
            new SplitPane(new SplitList("/base/catalog/long-split", "catalog.split.list", rows) { MoreHref = shown < CatalogueExamples.LongTotal ? "/base/catalog/long-split?after=" + shown : null }) { TitleKey = "catalog.split.list" },
            new SplitPane(new El(Tag.P, new Text(_entry == 0 ? "Choose an entry." : "Entry " + _entry))) { Title = "Entry" }));
    }
}
