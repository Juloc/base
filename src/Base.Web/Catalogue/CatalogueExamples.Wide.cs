using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The example of <c>PanelRow.VeryWide</c>. Same rules as <c>CatalogueExamples.cs</c>: the C# shown is the text between <c>// show</c> and <c>// end</c>.</summary>
internal static partial class CatalogueExamples
{
    [Example("Frame", "Very wide columns", "PanelRow with VeryWide = true: two or three columns beside each other only when the content itself is 1700 px wide (a container query; a 2560 px window has them, a 1440 px one does not), under each other in the order written otherwise, each at its own height. A chart with Grow = true then follows the height of the window, up to 480 px.", typeof(PanelRow), typeof(Chart), Wide = true)]
    private static IComponent VeryWideExample()
    {
        // show
        var today = ChartSample.Today;
        var on = new[] { 0, 1 };
        return new PanelRow(
            (2, new Chart("catalog-wide", ChartSample.Series(on), ChartSample.Points("12m", on, today)) { TitleKey = "catalog.chart.stacked", Kind = ChartKind.BarsStacked, Height = 220, Grow = true }),
            (1, new El(Tag.Div,
                new NumberStrip("catalog.live.result", new NumberBox(Ic.Activity, 1240, "catalog.live.total"), new NumberBox(Ic.User, 12, "catalog.live.parts")),
                new Card("catalog.nav.open", new El(Tag.P, new Text("A second column: numbers and a few lines of what they mean.")))).Class("stack")),
            (1, new Card("catalog.nav.done", new El(Tag.P, new Text("A third column: a list or a note.")))))
        { VeryWide = true };
        // end
    }
}
