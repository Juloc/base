using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>
/// The chart family: area, bars (grouped, stacked, horizontal), lines, ring and pie, a calendar heat grid, sparklines and meters, each with a data selector under it (a capsule of links: the range or the series;
/// with script the chart is swapped in place, without it the link loads the page again). The sample data are made by a formula (<see cref="Wave"/>), the same on every load.
/// </summary>
internal static partial class CatalogueExamples
{
    private static readonly string[] MonthNames = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    /// <summary>A believable number: a base, a slow wave, a quick wave and a little drift, whole and never below zero. Each line of data has its own seed.</summary>
    private static double Wave(int i, int seed, double baseline, double amp)
        => Math.Max(0, Math.Round(baseline + amp * (0.6 * Math.Sin(i * 0.52 + seed * 1.7) + 0.4 * Math.Sin(i * 1.3 + seed * 0.9)) + i * baseline * 0.004));

    /// <summary>The data selector under a chart: a capsule of links, the chosen one marked; <paramref name="options"/> are the values and their text keys.</summary>
    private static Capsule Choose(string current, params (string Value, string Key)[] options)
        => new("catalog.chart.range", options.Select(o => new NavLink(Catalogue.PickHref(o.Value), o.Key, o.Value == current)).ToArray());

    private static string Chosen(string id, string fallback, params string[] allowed) => Catalogue.Pick(id, fallback) is var v && allowed.Contains(v) ? v : fallback;

    private static readonly (string Value, string Key)[] Spans = [("7d", "catalog.chart.7d"), ("30d", "catalog.chart.30d"), ("12m", "catalog.chart.12m")];

    private static ChartPoint[] Months(int count, int series, int firstYear = 2025)
    {
        var points = new ChartPoint[count];
        for (var i = 0; i < count; i++)
        {
            var month = (12 - count % 12 + i) % 12;
            var values = new double[series];
            for (var s = 0; s < series; s++) values[s] = Wave(i, s + 1, s == 0 ? 820 : 300 - s * 40, s == 0 ? 20 : 120 - s * 12);
            points[i] = new ChartPoint(MonthNames[month], values) { TitleKey = "catalog.live.chart.month", TitleValues = [("month", MonthNames[month]), ("year", (firstYear + (i + 12 - count % 12 >= 12 ? 1 : 0)).ToString())] };
        }
        return points;
    }

    private static ChartPoint[] Days(int count, int series, int baseline)
    {
        var points = new ChartPoint[count];
        var start = new DateOnly(2026, 12, 19).AddDays(1 - count);
        for (var i = 0; i < count; i++)
        {
            var values = new double[series];
            for (var s = 0; s < series; s++) values[s] = Wave(i, s + 3, baseline / (s + 1.4), baseline / (s + 3.0));
            points[i] = new ChartPoint(start.AddDays(i).ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture), values);
        }
        return points;
    }

    private static readonly ChartSeries[] SpendingSeries = [ChartSeries.Keyed("catalog.live.chart.rent"), new("Food"), new("Transport"), new("Fun"), new("Other")];
    private static readonly ChartSeries[] Traffic = [new("Web"), new("App"), new("API"), new("Mail"), new("Other")];

    [Example("Charts", "Chart", "A stacked area chart drawn on the server: smooth layers in the category colours (or a tone: ok, warn, danger, and neutral for a series that is neither good nor bad), a raised card with the plot set in, three soft guide lines with their numbers (four round steps, whole numbers for counts), an axis, a legend of chips and a sentence and a hidden table for a screen reader. The title of a tip is a text key with values (ChartPoint.TitleKey and TitleValues), so it follows the person's language. With script a dark tip with every value follows the pointer, a tap and the arrow keys, and the chips of the legend hide or show a layer. Under the chart the data selector (Under) chooses the range; without script it is a link and the page loads again, with script the chart is swapped in place.", typeof(Chart), typeof(ChartSeries), typeof(ChartPoint), typeof(ChartKind), typeof(Capsule))]
    private static IComponent ChartExample()
    {
        // show
        var span = Chosen("chart", "12m", "6m", "12m", "24m");
        var count = span switch { "6m" => 6, "24m" => 24, _ => 12 };
        return new Chart("catalog-chart", SpendingSeries, Months(count, 5))
        {
            TitleKey = "catalog.live.chart.title",
            Under = Choose(span, ("6m", "catalog.chart.6m"), ("12m", "catalog.chart.12m"), ("24m", "catalog.chart.24m")),
        };
        // end
    }

    [Example("Charts", "Chart bars", "The same data as grouped bars (Kind = ChartKind.Bars): a group of vertical raised bars per point, one bar per series side by side, with a light edge on top and a soft shadow under. The scale is the highest single value, not the sum; the legend, the tip, Format and Height work as on the area chart. The data selector chooses which years are drawn.", typeof(Chart), typeof(ChartKind))]
    private static IComponent ChartBarsExample()
    {
        // show
        var show = Chosen("chart-bars", "both", "both", "2026", "2025");
        var points = new ChartPoint[12];
        for (var i = 0; i < 12; i++) points[i] = new ChartPoint(MonthNames[i], show switch { "2026" => [Wave(i, 5, 180, 70)], "2025" => [Wave(i, 8, 150, 60)], _ => [Wave(i, 5, 180, 70), Wave(i, 8, 150, 60)] });
        ChartSeries[] series = show switch { "2026" => [new ChartSeries("2026", 1)], "2025" => [new ChartSeries("2025", 0)], _ => [new ChartSeries("2026", 1), new ChartSeries("2025", 0)] };
        return new Chart("catalog-chart-bars", series, points)
        {
            Kind = ChartKind.Bars, Height = 190,
            Under = Choose(show, ("both", "catalog.chart.both"), ("2026", "catalog.chart.y2026"), ("2025", "catalog.chart.y2025")),
        };
        // end
    }

    [Example("Charts", "Chart stacked bars", "One raised bar per point with the series stacked on each other (Kind = ChartKind.BarsStacked); the scale is the highest sum, so the bar's height is the total and the colours are its parts. The data selector changes the span: 7 days, 30 days or 12 months.", typeof(Chart), typeof(ChartKind))]
    private static IComponent ChartStackedExample()
    {
        // show
        var span = Chosen("chart-stacked", "12m", "7d", "30d", "12m");
        var points = span switch { "7d" => Days(7, 5, 900), "30d" => Days(30, 5, 900), _ => Months(12, 5) };
        return new Chart("catalog-chart-stacked", SpendingSeries, points) { Kind = ChartKind.BarsStacked, Height = 200, Under = Choose(span, Spans) };
        // end
    }

    [Example("Charts", "Chart horizontal bars", "One row per point with a bar per series (Kind = ChartKind.BarsHorizontal): the names of the rows stand at the left, the values under the bars. Good for a ranking or long names; the height is the plot's usual Height, so give a chart with many rows more of it. The data selector chooses the month.", typeof(Chart), typeof(ChartKind))]
    private static IComponent ChartBarsHorizontalExample()
    {
        // show
        var month = Chosen("chart-bars-h", "both", "both", "this", "last");
        string[] names = ["Files", "Photos", "Notes", "Calendar", "Mail", "Contacts", "Tasks", "Maps"];
        var points = new ChartPoint[names.Length];
        for (var i = 0; i < names.Length; i++) points[i] = new ChartPoint(names[i], month switch { "this" => [Wave(i, 2, 60 - i * 5, 12)], "last" => [Wave(i, 6, 55 - i * 5, 12)], _ => [Wave(i, 2, 60 - i * 5, 12), Wave(i, 6, 55 - i * 5, 12)] });
        ChartSeries[] series = month switch { "this" => [new ChartSeries("This month", 0)], "last" => [new ChartSeries("Last month", 6)], _ => [new ChartSeries("This month", 0), new ChartSeries("Last month", 6)] };
        return new Chart("catalog-chart-bars-h", series, points)
        {
            Kind = ChartKind.BarsHorizontal, Height = 300,
            Under = Choose(month, ("both", "catalog.chart.both"), ("this", "catalog.chart.this"), ("last", "catalog.chart.last")),
        };
        // end
    }

    [Example("Charts", "Chart stacked horizontal bars", "A row per point with its series stacked in it (Kind = ChartKind.BarsHorizontalStacked): the length of a row is its total. The data selector turns series on and off by group.", typeof(Chart), typeof(ChartKind))]
    private static IComponent ChartStackedHorizontalExample()
    {
        // show
        var group = Chosen("chart-stacked-h", "all", "all", "web", "other");
        string[] names = ["Berlin", "Jakarta", "Lyon", "Oslo", "Porto", "Turin"];
        ChartSeries[] all = [new("Web"), new("App", 2), new("API", 3)];
        int[] keep = group switch { "web" => [0, 1], "other" => [2], _ => [0, 1, 2] };
        var points = new ChartPoint[names.Length];
        for (var i = 0; i < names.Length; i++) points[i] = new ChartPoint(names[i], keep.Select(k => Wave(i, k + 4, 40 + k * 8, 14)).ToArray());
        return new Chart("catalog-chart-stacked-h", keep.Select(k => all[k]).ToArray(), points)
        {
            Kind = ChartKind.BarsHorizontalStacked, Height = 220,
            Under = Choose(group, ("all", "catalog.chart.all"), ("web", "catalog.chart.web"), ("other", "catalog.chart.api")),
        };
        // end
    }

    [Example("Charts", "Chart lines", "Lines, one per series, each from its own value (Kind = ChartKind.Line): smooth, round and raised with a soft shadow, scaled by the highest single value. Five series over the last days; the data selector chooses 7, 30 or 90 days, and the chips of the legend hide a line.", typeof(Chart), typeof(ChartKind))]
    private static IComponent ChartLinesExample()
    {
        // show
        var span = Chosen("chart-lines", "30d", "7d", "30d", "90d");
        var points = Days(span switch { "7d" => 7, "90d" => 90, _ => 30 }, 5, 900);
        return new Chart("catalog-chart-lines", Traffic, points)
        {
            Kind = ChartKind.Line, Height = 220,
            Under = Choose(span, ("7d", "catalog.chart.7d"), ("30d", "catalog.chart.30d"), ("90d", "catalog.chart.90d")),
        };
        // end
    }

    [Example("Charts", "Donut", "A ring of arcs, one per part, raised from the card, with the total in the middle and a legend that lists every part with its value and share (Donut). Hovering or focusing a legend line dims the other arcs without script. The data selector chooses the period.", typeof(Donut))]
    private static IComponent DonutExample()
    {
        // show
        var span = Chosen("donut", "30d", "7d", "30d", "12m");
        var scale = span switch { "7d" => 1.0, "12m" => 12.0, _ => 4.0 };
        double[] values = [Math.Round(412 * scale), Math.Round(268 * scale), Math.Round(190 * scale), Math.Round(121 * scale), Math.Round(64 * scale), Math.Round(38 * scale)];
        ChartSeries[] parts = [new("Web"), new("App"), new("API"), new("Mail"), new("Print"), new("Other")];
        return new Donut("catalog-donut", parts, values) { TitleKey = "catalog.chart.visits", CentreKey = "catalog.chart.visits_unit", Under = Choose(span, Spans) };
        // end
    }

    [Example("Charts", "Pie", "The same part as a full pie (Donut with Pie = true), for a few parts where the total in the middle is not needed.", typeof(Donut))]
    private static IComponent PieExample()
    {
        // show
        var span = Chosen("pie", "30d", "7d", "30d", "12m");
        var scale = span switch { "7d" => 1.0, "12m" => 12.0, _ => 4.0 };
        double[] values = [Math.Round(54 * scale), Math.Round(31 * scale), Math.Round(22 * scale), Math.Round(9 * scale)];
        ChartSeries[] parts = [new("Done", Tone: "ok"), new("Open", 0), new("Waiting", Tone: "warn"), new("Late", Tone: "danger")];
        return new Donut("catalog-pie", parts, values) { TitleKey = "catalog.chart.tasks", Pie = true, Under = Choose(span, Spans) };
        // end
    }

    [Example("Charts", "Heat grid", "A calendar grid (HeatGrid): one small raised cell per day, weeks as columns, the seven days of a week as rows, five steps of one category colour, set into a hollow; each cell has its value as a tip. On a phone it scrolls inside its own box only. The data selector chooses 12, 26 or 52 weeks.", typeof(HeatGrid))]
    private static IComponent HeatGridExample()
    {
        // show
        var span = Chosen("heat", "26w", "12w", "26w", "52w");
        var weeks = span switch { "12w" => 12, "52w" => 52, _ => 26 };
        var values = new double[weeks * 7];
        for (var i = 0; i < values.Length; i++) values[i] = i % 7 >= 5 ? Wave(i, 3, 2, 2) : Wave(i, 4, 7, 6);
        return new HeatGrid("catalog-heat", values) { TitleKey = "catalog.chart.activity", Colour = 2, Under = Choose(span, ("12w", "catalog.chart.12w"), ("26w", "catalog.chart.26w"), ("52w", "catalog.chart.52w")) };
        // end
    }

    [Example("Charts", "Sparklines and meters", "The small members of the family: a Spark (a line and its soft area in a cell or a card, in a category colour or a tone) and a Meter (a share of a total as a set-in track with a raised fill, with an optional mark for a limit). The data selector chooses how many days the sparklines show.", typeof(Spark), typeof(Meter), typeof(Card))]
    private static IComponent SparkMeterExample()
    {
        // show
        var span = Chosen("spark", "30d", "7d", "30d", "90d");
        var n = span switch { "7d" => 7, "90d" => 90, _ => 30 };
        double[] Line(int seed, double b, double a) => Enumerable.Range(0, n).Select(i => Wave(i, seed, b, a)).ToArray();
        return new Card("catalog.chart.kpi",
            new Spark(Line(1, 120, 40)) { Cat = 0, Label = "Requests" },
            new Spark(Line(2, 60, 25)) { Cat = 2, Label = "Sign-ins" },
            new Spark(Line(3, 30, 20)) { Tone = "danger", Label = "Errors" },
            new Spark(Line(4, 80, 30)) { Cat = 6, Label = "Uploads" },
            new Meter(7.4, 10) { LabelText = "Storage", Text = "7.4 of 10 GB", Mark = 8 },
            new Meter(62, 100) { LabelText = "Backups", Cat = 4 },
            new Meter(91, 100) { LabelText = "Disk", Tone = "danger" },
            Choose(span, ("7d", "catalog.chart.7d"), ("30d", "catalog.chart.30d"), ("90d", "catalog.chart.90d")));
        // end
    }
}
