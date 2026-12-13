using System.Globalization;
using System.Text;

namespace Base.Ui;

/// <summary>
/// One layer of a <see cref="Chart"/>: the name that stands in the legend, the tip and the chart's sentence, and the category colour 0 to 9 (<c>--cat-n</c>); without one (and without a tone) the series is graphite (UI-01) in a chart of two series or fewer and in a stacked one, else it takes the category colour of its own index. The name is words of the data (a plain text, encoded
/// when written) or, made with <see cref="Keyed"/>, a text key of the person's language (the page's <c>Define</c> has no text set; the sentence of the chart takes the key's words as a value).
/// </summary>
public readonly record struct ChartSeries(string Label, int Colour = -1, string Tone = "")
{
    /// <summary>The key of the name, when it is a text of the base or the app; it wins over <see cref="Label"/>.</summary>
    public string? LabelKey { get; init; }

    /// <summary>
    /// Only for <see cref="ChartKind.Line"/> (decision 676): the index of another series. This series is then not drawn as a line but as the band between it and that series (class <c>ch-band</c>, legend swatch <c>ch-sw-band</c>), on every stretch of places
    /// where both have a value. -1 (the default) is a line. The other series must itself be a line.
    /// </summary>
    public int BandTo { get; init; } = -1;

    /// <summary>A series whose name is a text key: <c>ChartSeries.Keyed("stats.allowed", 1)</c>.</summary>
    public static ChartSeries Keyed(string labelKey, int colour = -1, string tone = "") => new("", colour, tone) { LabelKey = labelKey };

    internal void WriteName(ref Html h) => PartWords.Put(ref h, LabelKey, Label);

    /// <summary>The name as plain text, for the sentence of the chart.</summary>
    internal string NameIn(in Html h) => LabelKey is { } key ? h.Plain(key) : Label;
}

/// <summary>
/// How a <see cref="Chart"/> draws its series: stacked <see cref="Area"/> layers (the default), <see cref="Bars"/> (a group of vertical bars per point, one bar per series side by side), <see cref="BarsHorizontal"/> (one row per point, a bar per series)
/// or <see cref="Line"/> (one smooth line per series, its values may be negative, <see cref="double.NaN"/> is a gap; decision 675).
/// </summary>
public enum ChartKind { Area, Bars, BarsHorizontal, Line }

/// <summary>One place on the x axis: its label, the title the tip shows (the label when null) and one value per series, in the order of the series.</summary>
public readonly record struct ChartPoint(string Label, double[] Values, string? Title = null)
{
    /// <summary>The title of the tip as a text key of the person's language (an hour "00-01" from <c>{from}</c> and <c>{to}</c>); wins over <see cref="Title"/>. Translated when written, so the page's <c>Define</c> needs no text set.</summary>
    public string? TitleKey { get; init; }

    /// <summary>The words of the data in the text of <see cref="TitleKey"/>, each encoded: <c>TitleValues = [("from", "00:00"), ("to", "01:00")]</c>. The array is the page's.</summary>
    public (string Name, string Value)[]? TitleValues { get; init; }

    /// <summary>The day this place stands for (decision 522): the chart writes its label as the axis form of the language (<c>19 Oct</c>, German <c>19. Okt.</c>) and, when <see cref="TitleKey"/> has no <see cref="TitleValues"/>, the tip's <c>{date}</c> as the short date. <see cref="Label"/> is then only a fallback.</summary>
    public DateOnly? Day { get; init; }

    /// <summary>Only for <see cref="ChartKind.Line"/>: the figures of this place are only calculated, so the stretch of each line that runs into it is drawn lighter (<c>ch-faint</c>, decision 676).</summary>
    public bool Faint { get; init; }
}

/// <summary>
/// The arithmetic of a chart, pure and tested: the top of the scale, the smooth curve through the points and the closed path of a layer. Ported from <c>chart()</c> of 0.x; the same numbers draw the same picture.
/// </summary>
public static class ChartMath
{
    /// <summary>
    /// The top of the scale: four equal steps, each a round number (1 to 10 times a power of ten, in round steps); whole numbers when the data are whole (counts), so no guide reads "1.5".
    /// A chart of nothing (no value above zero) has the scale 0 to 4.
    /// </summary>
    public static double NiceMax(double value, bool whole)
    {
        if (!(value > 0)) return 4;
        var raw = value / 4;
        var e = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        foreach (var m in Steps)
        {
            var step = m * e;
            if (step < raw || (whole && Math.Abs(step - Math.Round(step)) > 1e-9)) continue;
            return 4 * step;
        }
        return 4 * 10 * e;
    }

    private static readonly double[] Steps = [1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10];

    /// <summary>
    /// The smooth curve through points (x ascending) as cubic segments <c>[c1x, c1y, c2x, c2y, x, y]</c>: monotone, so a layer never swings below the one under it (Fritsch-Carlson, as 0.x drew it).
    /// Fewer than two points have no segment.
    /// </summary>
    public static double[][] Curve(ReadOnlySpan<(double X, double Y)> pts)
    {
        var n = pts.Length;
        if (n < 2) return [];
        var dx = new double[n - 1];
        var slope = new double[n - 1];
        var m = new double[n];
        for (var i = 0; i < n - 1; i++) { dx[i] = pts[i + 1].X - pts[i].X; slope[i] = (pts[i + 1].Y - pts[i].Y) / dx[i]; }
        m[0] = slope[0];
        m[n - 1] = slope[n - 2];
        for (var i = 1; i < n - 1; i++) m[i] = slope[i - 1] * slope[i] <= 0 ? 0 : (slope[i - 1] + slope[i]) / 2;
        for (var i = 0; i < n - 1; i++)
        {
            if (slope[i] == 0) { m[i] = 0; m[i + 1] = 0; continue; }
            var a = m[i] / slope[i];
            var b = m[i + 1] / slope[i];
            var s = a * a + b * b;
            if (s > 9) { var k = 3 / Math.Sqrt(s); m[i] = k * a * slope[i]; m[i + 1] = k * b * slope[i]; }
        }
        var result = new double[n - 1][];
        for (var i = 0; i < n - 1; i++)
            result[i] = [pts[i].X + dx[i] / 3, pts[i].Y + m[i] * dx[i] / 3, pts[i + 1].X - dx[i] / 3, pts[i + 1].Y - m[i + 1] * dx[i] / 3, pts[i + 1].X, pts[i + 1].Y];
        return result;
    }

    /// <summary>Share of a category slot the bars of one point take together; the rest is the gap between two points.</summary>
    public const double BarGroupShare = 0.72;

    /// <summary>
    /// Where one bar stands along the category axis, in the 0 to 100 of the plot: the axis is cut in <paramref name="groups"/> equal slots, the bars of a point share <see cref="BarGroupShare"/> of its slot, centred, side by side in the order of the series.
    /// </summary>
    public static (double Start, double Size) BarSlot(int group, int groups, int bar, int bars)
    {
        var slot = 100.0 / groups;
        var width = slot * BarGroupShare;
        var size = width / bars;
        return (group * slot + (slot - width) / 2 + bar * size, size);
    }

    /// <summary>The length of a bar along the value axis, in the 0 to 100 of the plot (a value below zero has none, one above the top is cut at it).</summary>
    public static double BarLength(double value, double top) => value > 0 ? Math.Min(100, value / top * 100) : 0;

    /// <summary>
    /// The scale of a line chart: four equal steps of a round size that hold every value from <paramref name="min"/> to <paramref name="max"/> (a series that goes below zero has its bottom below it); the first guide (25 %) is a step above the bottom.
    /// One value alone (min equal to max) gets a range around it, never an empty one. Ported from the stopgap of Finanzen (decision 675).
    /// </summary>
    public static (double Lo, double Hi, double Step) Range(double min, double max)
    {
        if (!(max > min)) { var one = max == 0 ? 1 : Math.Abs(max) * 0.1; return (min - one, max + one * 3, one); }
        var step = NiceMax((max - min) * 1.05, false) / 4;
        var lo = Math.Floor(min / step) * step;
        while (lo + 4 * step < max) step = NiceMax(step * 4 * 1.2, false) / 4;
        lo = Math.Floor(min / step) * step;
        return (lo, lo + 4 * step, step);
    }

    /// <summary>A number in a path: two decimals at most, no trailing zeros, always with a point.</summary>
    public static string Num(double v)
    {
        var r = Math.Round(v, 2);
        return (r == 0 ? 0 : r).ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>The closed path of one layer: along its top, back along its bottom.</summary>
    public static string LayerPath(ReadOnlySpan<(double X, double Y)> top, ReadOnlySpan<(double X, double Y)> bottom)
    {
        var sb = new StringBuilder(64 + top.Length * 48);
        sb.Append('M').Append(Num(top[0].X)).Append(' ').Append(Num(top[0].Y));
        foreach (var s in Curve(top)) { sb.Append('C'); for (var i = 0; i < 6; i++) { if (i > 0) sb.Append(' '); sb.Append(Num(s[i])); } }
        var last = bottom[^1];
        sb.Append('L').Append(Num(last.X)).Append(' ').Append(Num(last.Y));
        var back = Curve(bottom);
        for (var i = back.Length - 1; i >= 0; i--)
        {
            var s = back[i];
            var from = bottom[i];
            sb.Append('C').Append(Num(s[2])).Append(' ').Append(Num(s[3])).Append(' ').Append(Num(s[0])).Append(' ').Append(Num(s[1])).Append(' ').Append(Num(from.X)).Append(' ').Append(Num(from.Y));
        }
        return sb.Append('Z').ToString();
    }

    private static readonly NumberFormatInfo German = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    /// <summary>A value as the chart writes it when the page gave no format: whole numbers without decimals, else two at most, in the language's own way (a comma in German and Indonesian). Written by hand because the app may run without globalization data.</summary>
    public static string Format(double value, string language)
    {
        var info = language is "de" or "id" ? German : NumberFormatInfo.InvariantInfo;
        return Math.Abs(value - Math.Round(value)) < 1e-9 ? Math.Round(value).ToString("#,##0", info) : value.ToString("#,##0.##", info);
    }
}

/// <summary>
/// A chart (<c>chart()</c> of 0.x) drawn on the server, by default stacked areas; with <see cref="Kind"/> it is vertical or horizontal bars, one per series side by side, scaled by the highest single value: smooth layers (the first series is the bottom one), three faint guide lines with their numbers, an axis of up to five labels, a legend and
/// a sentence that sums it up for a screen reader, with a table of every value (hidden, read by a screen reader and by the script). The colours are the category colours (<c>--cat-n</c>), as classes.
/// Without script that is the whole chart. With script (<c>Chart.js</c>) a dark tip with every value of a place follows the pointer, a tap and the arrow keys, with a dashed cursor. The legend keys become buttons
/// that hide or show the layer of a series (<c>aria-pressed</c>, keyboard); the scale stays as the server drew it and the layers that stay are stacked again from 0 (decision 534: data-top on the svg, data-v on a layer), and the hidden table keeps every value. Without script the legend is plain text.
/// A page that wants the scale recomputed for other series still does it on the server (a link with another query, D1).
/// </summary>
/// <param name="id">The id of the chart on its page (the summary is tied to the plot by it).</param>
/// <param name="series">The layers, the first at the bottom.</param>
/// <param name="points">The places on the x axis in order, each with one value per series.</param>
public sealed class Chart(string id, IReadOnlyList<ChartSeries> series, IReadOnlyList<ChartPoint> points) : IComponent
{
    public const int MinHeight = 100, MaxHeight = 400, HeightStep = 10, DefaultHeight = 190, MaxLabels = 5, MaxBarLabels = 12;

    /// <summary>The title (a text key); null for a chart without a head.</summary>
    public string? TitleKey { get; init; }

    /// <summary>What stands at the right of the title: tabs, a link bar.</summary>
    public IComponent? Actions { get; init; }

    /// <summary>How a value is written (the legend, the guide numbers, the tip). Null: whole numbers or two decimals, in the language of the request.</summary>
    public Func<double, string>? Format { get; init; }

    /// <summary>How the series are drawn (default stacked areas). The bars start at zero and are scaled by the highest single value, not by the sum.</summary>
    public ChartKind Kind { get; init; } = ChartKind.Area;

    /// <summary>The height of the plot in px: a multiple of 10 from 100 to 400 (a class of the stylesheet, since a page may not write a style).</summary>
    public int Height { get; init; } = DefaultHeight;

    /// <summary>Only for <see cref="ChartKind.Line"/> (decision 675): the scale includes 0 (the default), so a line of big figures does not look flat or steep by the scale. False: the scale holds just the values.</summary>
    public bool FromZero { get; init; } = true;

    /// <summary>Only for <see cref="ChartKind.Line"/> (decision 676): from this place (its index) on the lines are dashed (<c>ch-dash</c>), for figures that are only a forecast. Null: no dashes.</summary>
    public int? DashedFrom { get; init; }

    /// <summary>Only for <see cref="ChartKind.Line"/> (decision 676): the place (its index) of a day the person has chosen, marked by a dashed vertical line (<c>ch-chosen</c>) that stays. Null: none.</summary>
    public int? Chosen { get; init; }

    /// <summary>
    /// A local path with <c>{day}</c> in it (<c>/forecast/day={day}</c>; it begins with "/" but not "//", else ArgumentException) that every place's day goes into (decision 676): with script (<c>Chart.js</c>) a tap or click on the plot, or Enter on its keyboard cursor, goes
    /// to the address of that place, <c>{day}</c> being its ISO day (<c>2026-12-13</c>, encoded). It needs <see cref="ChartPoint.Day"/> on every point. WITHOUT script the chart has no tap: the page offers its own way to choose a day (Finanzen: a date field) and says which place is
    /// <see cref="Chosen"/>.
    /// </summary>
    public string? ChooseAddress { get; init; }

    // the ISO days of the places, kept when the labels are written again (the rewrite drops Day)
    private string[]? Days { get; init; }

    public static bool IsHeight(int px) => px is >= MinHeight and <= MaxHeight && px % HeightStep == 0;

    public void Write(ref Html h)
    {
        // places that stand for a day get their labels in the language of the page (decision 522): the chart is written again with those
        var withDays = false;
        for (var i = 0; i < points.Count && !withDays; i++) withDays = points[i].Day is not null;
        CheckAddress();
        if (withDays)
        {
            var spec = h.Texts.Format;
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(h.Context.Now, h.Context.Zone).DateTime);
            var made = new ChartPoint[points.Count];
            var days = new string[points.Count];
            Span<char> b = stackalloc char[Base.Ui.Format.BufferSize];
            for (var i = 0; i < made.Length; i++)
            {
                var p = points[i];
                if (p.Day is not { } day) { made[i] = p; days[i] = ""; continue; }
                days[i] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var label = new string(b[..Base.Ui.Format.Axis(b, day, spec)]);
                var shortDate = new string(b[..Base.Ui.Format.ShortDate(b, day, today, spec)]);
                made[i] = p with { Label = label, TitleValues = p.TitleValues ?? (p.TitleKey is not null ? [("date", shortDate)] : null), Day = null };
            }
            new Chart(id, series, made) { TitleKey = TitleKey, Actions = Actions, Format = Format, Kind = Kind, Height = Height, FromZero = FromZero, DashedFrom = DashedFrom, Chosen = Chosen, ChooseAddress = ChooseAddress, Days = ChooseAddress is null ? null : days }.Write(ref h);
            return;
        }
        if (series.Count == 0) throw new ArgumentException("A chart has at least one series.", nameof(series));
        if (!IsHeight(Height) && Height != DefaultHeight) throw new ArgumentOutOfRangeException(nameof(Height), "The plot is a multiple of 10 px from 100 to 400.");
        for (var i = 0; i < points.Count; i++)
            if (points[i].Values.Length != series.Count) throw new ArgumentException($"The point '{points[i].Label}' has {points[i].Values.Length} values for {series.Count} series.", nameof(points));

        CheckValues();
        var lang = h.Texts.Language;
        var format = Format ?? (v => ChartMath.Format(v, lang));
        var n = points.Count;
        var line = Kind == ChartKind.Line;
        var whole = true;
        var topSum = 0.0;
        for (var i = 0; i < n && whole; i++) foreach (var v in points[i].Values) if (Math.Abs(v - Math.Round(v)) > 1e-9) { whole = false; break; }
        var bars = Kind is ChartKind.Bars or ChartKind.BarsHorizontal;
        for (var i = 0; i < n; i++) { var sum = 0.0; foreach (var v in points[i].Values) { if (line) continue; if (bars) { if (v > sum) sum = v; } else sum += v; } if (sum > topSum) topSum = sum; }
        var top = ChartMath.NiceMax(topSum, whole);
        var (lo, hi) = (0.0, top);
        if (line) (lo, hi) = LineRange(n);

        h.Use("c/Chart.js");
        h.Open(Tag.Figure); h.Class("panel"u8); h.Class("chart"u8);
        if (TitleKey is not null || Actions is not null)
        {
            h.Open(Tag.Figcaption); h.Class("ch-head"u8);
            h.Open(Tag.Strong); if (TitleKey is not null) h.T(TitleKey); h.Close(Tag.Strong);
            Actions?.Write(ref h);
            h.Close(Tag.Figcaption);
        }

        // D6 (decision 425): a chart without a place says so in a short sentence, not as an empty plot with its guides
        if (n == 0)
        {
            h.Open(Tag.P); h.Class("ch-empty"u8); h.T("chart.empty"); h.Close(Tag.P);
            h.Close(Tag.Figure);
            return;
        }

        // the legend: what each colour is (plain text; with script the keys become buttons that hide a layer, data-k ties a key to its layer)
        h.Open(Tag.Div); h.Class("ch-legend"u8); h.Set(Attr.Role, "group"); h.AttrT(Attr.AriaLabel, "chart.legend");
        for (var s = 0; s < series.Count; s++)
        {
            h.Open(Tag.Span); h.Class("ch-key"u8); h.Set(DataKey, s.ToString(CultureInfo.InvariantCulture));
            h.Open(Tag.I); h.Class("ch-swatch"u8); h.Class(series[s].BandTo >= 0 ? "ch-sw-band" : SeriesClass(s)); h.Close(Tag.I);
            series[s].WriteName(ref h);
            h.Close(Tag.Span);
        }
        h.Close(Tag.Div);

        var summaryId = id + "-summary";
        h.Open(Tag.P); h.Class("sr-only"u8); h.Set(Attr.Id, summaryId);
        WriteSummary(ref h, format, n);
        h.Close(Tag.P);

        var horizontal = Kind == ChartKind.BarsHorizontal;
        // the y numbers (a horizontal chart: the names of the rows): the widest of them decides the room at the left (a class, as the script of 0.x measured it)
        var widest = 1;
        if (horizontal) for (var i = 0; i < n; i++) widest = Math.Max(widest, points[i].Label.Length);
        else for (var g = 1; g <= 3; g++) widest = Math.Max(widest, format(lo + (hi - lo) * g * 25 / 100).Length);
        h.Open(Tag.BChart); h.Class("ch-body"u8); h.Class("ch-yw-" + Math.Clamp(widest, 2, 12)); if (bars) h.Class(horizontal ? "ch-bars-h"u8 : "ch-bars"u8); else if (line) h.Class("ch-lines"u8);
        if (ChooseAddress is not null) h.Set(DataChoose, ChooseAddress);
        h.Open(Tag.Div); h.Class("ch-plot"u8); if (Height != DefaultHeight) h.Class("ch-h-" + Height); h.Set(Attr.Role, "group"); if (TitleKey is not null) h.AttrT(Attr.AriaLabel, TitleKey); h.Set(Attr.AriaDescribedBy, summaryId);
        h.Open(Tag.Div); h.Class("ch-y"u8); h.Set(Attr.AriaHidden, "true");
        if (horizontal) for (var i = 0; i < n; i++) { h.Open(Tag.Span); h.Text(points[i].Label); h.Close(Tag.Span); }
        else for (var g = 25; g <= 75; g += 25) { h.Open(Tag.Span); h.Class("ch-y-" + g); h.Text(format(lo + (hi - lo) * g / 100)); h.Close(Tag.Span); }
        h.Close(Tag.Div);
        h.Open(Tag.Svg); h.Class("ch-svg"u8); h.Set(Attr.Viewbox, "0 0 100 100"); h.Set(PreserveAspectRatio, "none"); h.Set(Attr.AriaHidden, "true"); h.Set(Attr.Focusable, "false"); if (Kind == ChartKind.Area) h.Set(DataTop, top.ToString("R", CultureInfo.InvariantCulture));
        for (var g = 25; g <= 75; g += 25) { h.Open(Tag.Path); h.Class("ch-guide"u8); h.Set(Attr.D, horizontal ? "M" + g + " 0V100" : "M0 " + (100 - g) + "H100"); h.Close(Tag.Path); }
        if (bars) WriteBars(ref h, top, n, horizontal); else if (line) WriteLines(ref h, lo, hi, n); else WriteLayers(ref h, top, n);
        h.Close(Tag.Svg);
        h.Close(Tag.Div);

        // the axis: up to five labels at their place on the line; on a phone every second one is dropped by the stylesheet (first, middle and last stay)
        h.Open(Tag.Div); h.Class("ch-axis"u8); h.Set(Attr.AriaHidden, "true");
        if (horizontal)
        {
            // the values: nought, the three guides and the top, under the plot
            for (var g = 0; g <= 100; g += 25)
            {
                h.Open(Tag.Span); h.Class("ch-x-" + g); if (g == 0) h.Class("first"u8); else if (g == 100) h.Class("last"u8); else if (g == 25 || g == 75) h.Class("ch-opt"u8);
                h.Text(format(top * g / 100)); h.Close(Tag.Span);
            }
        }
        else if (bars)
        {
            // a label under the middle of each group of bars (at most twelve; on a phone every second one is dropped when there are more than six)
            var shown = Math.Min(n, MaxBarLabels);
            for (var k = 0; k < shown; k++)
            {
                var i = shown == n ? k : (int)Math.Round((double)k * (n - 1) / (shown - 1));
                h.Open(Tag.Span); h.Class("ch-x-" + (int)Math.Round((i + 0.5) / n * 100)); h.Class("mid"u8); if (shown > 6 && k % 2 == 1) h.Class("ch-opt"u8);
                h.Text(points[i].Label); h.Close(Tag.Span);
            }
        }
        else
        {
            var count = Math.Min(n, MaxLabels);
            for (var k = 0; k < count; k++)
            {
                var i = count == 1 ? 0 : (int)Math.Round((double)k * (n - 1) / (count - 1));
                h.Open(Tag.Span);
                h.Class("ch-x-" + (n == 1 ? 50 : (int)Math.Round((double)i / (n - 1) * 100)));
                if (count > 1) { if (k == 0) h.Class("first"u8); else if (k == count - 1) h.Class("last"u8); }      // one label stands in the middle
                if (count == MaxLabels && k % 2 == 1) h.Class("ch-opt"u8);
                h.Text(points[i].Label);
                h.Close(Tag.Span);
            }
        }
        h.Close(Tag.Div);

        WriteData(ref h, format);
        h.Close(Tag.BChart);
        h.Close(Tag.Figure);
    }

    private static readonly Attr PreserveAspectRatio = Attr.Of("preserveaspectratio"), DataSeries = Attr.Data("s"), DataTitle = Attr.Data("title"), DataTotal = Attr.Data("total"), DataKey = Attr.Data("k"), DataValues = Attr.Data("v"), DataTop = Attr.Data("top"), DataChoose = Attr.Data("choose"), DataDay = Attr.Data("day");

    /// <summary>A series that has neither a colour nor a tone is graphite (UI-01: colour only for states) when the chart has two series or fewer or is stacked; the bars of three series or more still tell them apart by the category colours.</summary>
    private bool Graphite => series.Count <= 2 || Kind == ChartKind.Area;

    private string SeriesClass(int s) => series[s].Tone switch
    {
        "" when series[s].Colour is >= 0 and <= 9 => "ch-s" + series[s].Colour,
        "" => Graphite ? "ch-sg" + s % 4 : "ch-s" + s % 10,
        "ok" => "ch-sok",
        "warn" => "ch-swarn",
        "danger" => "ch-sdanger",
        "neutral" => "ch-sneutral",
        _ => throw new ArgumentException("A series has no tone '" + series[s].Tone + "' (empty, ok, warn, danger or neutral)."),
    };

    private void WriteSummary(ref Html h, Func<double, string> format, int n)
    {
        // the same sentence as 0.x (the plot's own label names the chart): how many values from where to where, then every series with its total and its peak
        h.T("chart.summary", [("n", n.ToString(CultureInfo.InvariantCulture)), ("from", points[0].Label), ("to", points[n - 1].Label)]);
        if (Kind == ChartKind.Line)
        {
            // a line has no total: where it starts, where it ends, its lowest and highest figure (a gap has none)
            for (var s = 0; s < series.Count; s++)
            {
                double start = double.NaN, end = double.NaN, low = double.MaxValue, high = double.MinValue;
                for (var i = 0; i < n; i++)
                {
                    var v = points[i].Values[s];
                    if (double.IsNaN(v)) continue;
                    if (double.IsNaN(start)) start = v;
                    end = v; low = Math.Min(low, v); high = Math.Max(high, v);
                }
                if (double.IsNaN(start)) continue;
                h.Text(" ");
                h.T("chart.line", [("name", series[s].NameIn(h)), ("start", format(start)), ("end", format(end)), ("low", format(low)), ("high", format(high))]);
            }
            return;
        }
        for (var s = 0; s < series.Count; s++)
        {
            double total = 0, peak = double.MinValue;
            for (var i = 0; i < n; i++) { var v = points[i].Values[s]; total += v; if (v > peak) peak = v; }
            h.Text(" ");
            h.T("chart.series", [("name", series[s].NameIn(h)), ("total", format(total)), ("peak", format(peak))]);
        }
    }

    // the address a tap chooses a day by: a path of this site, never another address (a "//" is another site's, and a backslash is read as "/" by a browser), with the place for the day, and a day on every place
    private void CheckAddress()
    {
        if (ChooseAddress is null) return;
        var a = ChooseAddress;
        if (a.Length == 0 || a[0] != '/' || a.Contains('\\') || (a.Length > 1 && a[1] == '/') || a.Any(char.IsControl) || a.Contains(' ') || !a.Contains("{day}", StringComparison.Ordinal))
            throw new ArgumentException("ChooseAddress is a local path (\"/\" but not \"//\") with {day} in it.", nameof(ChooseAddress));
        if (Days is null)
            for (var i = 0; i < points.Count; i++)
                if (points[i].Day is null) throw new ArgumentException($"ChooseAddress needs a Day on every point; '{points[i].Label}' has none.", nameof(points));
    }

    // what only a line chart can have, and what it may not have: a gap is for lines alone (an area or a bar of nothing is a 0, said by the page), a band, dashes and a chosen place are lines'
    private void CheckValues()
    {
        var line = Kind == ChartKind.Line;
        for (var i = 0; i < points.Count; i++)
            foreach (var v in points[i].Values)
                if (line ? double.IsInfinity(v) : !double.IsFinite(v))
                    throw new ArgumentException($"The point '{points[i].Label}' has {(double.IsNaN(v) ? "a gap (NaN), which only a line chart can draw" : "an infinite value")}.", nameof(points));
        if (!line)
        {
            if (series.Any(x => x.BandTo >= 0)) throw new ArgumentException("BandTo is for a line chart.", nameof(series));
            if (DashedFrom is not null || Chosen is not null) throw new ArgumentException("DashedFrom and Chosen are for a line chart.");
            return;
        }
        for (var s = 0; s < series.Count; s++)
        {
            var to = series[s].BandTo;
            if (to < 0) continue;
            if (to >= series.Count || to == s || series[to].BandTo >= 0) throw new ArgumentException($"The series {s} is a band to the series {to}, which is not a line of the chart.", nameof(series));
        }
        if (Chosen is { } c && (c < 0 || c >= points.Count)) throw new ArgumentOutOfRangeException(nameof(Chosen), "Chosen is the index of a place.");
    }

    // the scale of a line chart: every value that is not a gap, with 0 when FromZero; a chart of gaps only has the empty scale 0 to 4
    private (double Lo, double Hi) LineRange(int n)
    {
        double min = double.MaxValue, max = double.MinValue;
        for (var i = 0; i < n; i++) foreach (var v in points[i].Values) if (!double.IsNaN(v)) { min = Math.Min(min, v); max = Math.Max(max, v); }
        if (min > max) return (0, 4);
        if (FromZero) { min = Math.Min(min, 0); max = Math.Max(max, 0); }
        var (lo, hi, _) = ChartMath.Range(min, max);
        return (lo, hi);
    }

    /// <summary>
    /// The lines: a zero line when the scale crosses 0 (<c>ch-zero</c>), the bands, then every line as the stretches of places that have a figure each and look alike (solid or lighter, sure or dashed): a gap ends a stretch, two stretches share the place where they meet, and a figure
    /// between two gaps is a dot (the round end of a line of no length). A gap is never drawn as 0. Last the chosen place (<c>ch-chosen</c>).
    /// </summary>
    private void WriteLines(ref Html h, double lo, double hi, int n)
    {
        double Y(double v) => 100 - (v - lo) / (hi - lo) * 100;
        double X(int i) => n == 1 ? 50 : (double)i / (n - 1) * 100;
        if (lo < 0 && hi > 0) { h.Open(Tag.Path); h.Class("ch-zero"u8); h.Set(Attr.D, "M0 " + ChartMath.Num(Y(0)) + "H100"); h.Close(Tag.Path); }
        for (var s = 0; s < series.Count; s++)
        {
            var to = series[s].BandTo;
            if (to < 0 || n < 2) continue;
            for (var i = 0; i < n;)
            {
                if (double.IsNaN(points[i].Values[s]) || double.IsNaN(points[i].Values[to])) { i++; continue; }
                var j = i;
                while (j + 1 < n && !double.IsNaN(points[j + 1].Values[s]) && !double.IsNaN(points[j + 1].Values[to])) j++;
                if (j > i)
                {
                    var top = new (double X, double Y)[j - i + 1];
                    var bottom = new (double X, double Y)[j - i + 1];
                    for (var k = i; k <= j; k++) { top[k - i] = (X(k), Y(points[k].Values[s])); bottom[k - i] = (X(k), Y(points[k].Values[to])); }
                    h.Open(Tag.Path); h.Class("ch-layer"u8); h.Class("ch-band"u8); h.Set(DataKey, s.ToString(CultureInfo.InvariantCulture)); h.Set(Attr.D, ChartMath.LayerPath(top, bottom)); h.Close(Tag.Path);
                }
                i = j + 1;
            }
        }
        for (var s = 0; s < series.Count; s++)
        {
            if (series[s].BandTo >= 0) continue;
            bool Dashed(int i) => DashedFrom is { } d && i >= d;
            bool Joined(int i) => !double.IsNaN(points[i].Values[s]) && !double.IsNaN(points[i + 1].Values[s]);
            for (var i = 0; i < n - 1;)
            {
                if (!Joined(i)) { i++; continue; }
                var (faint, dash) = (points[i + 1].Faint, Dashed(i));
                var j = i + 1;
                while (j < n - 1 && Joined(j) && points[j + 1].Faint == faint && Dashed(j) == dash) j++;
                var pts = new (double X, double Y)[j - i + 1];
                for (var k = i; k <= j; k++) pts[k - i] = (X(k), Y(points[k].Values[s]));
                Line(ref h, pts, s, faint, dash);
                i = j;
            }
            for (var i = 0; i < n; i++)
                if (!double.IsNaN(points[i].Values[s]) && (i == 0 || double.IsNaN(points[i - 1].Values[s])) && (i == n - 1 || double.IsNaN(points[i + 1].Values[s])))
                    Line(ref h, new (double X, double Y)[] { (X(i), Y(points[i].Values[s])), (X(i), Y(points[i].Values[s])) }, s, points[i].Faint, false);
        }
        if (Chosen is { } c) { h.Open(Tag.Path); h.Class("ch-chosen"u8); h.Set(Attr.D, "M" + ChartMath.Num(X(c)) + " 0V100"); h.Close(Tag.Path); }
    }

    private void Line(ref Html h, ReadOnlySpan<(double X, double Y)> pts, int s, bool faint, bool dash)
    {
        var sb = new StringBuilder(64 + pts.Length * 40);
        sb.Append('M').Append(ChartMath.Num(pts[0].X)).Append(' ').Append(ChartMath.Num(pts[0].Y));
        if (pts.Length == 2 && pts[0] == pts[1]) sb.Append('L').Append(ChartMath.Num(pts[1].X)).Append(' ').Append(ChartMath.Num(pts[1].Y));
        else foreach (var c in ChartMath.Curve(pts)) { sb.Append('C'); for (var i = 0; i < 6; i++) { if (i > 0) sb.Append(' '); sb.Append(ChartMath.Num(c[i])); } }
        h.Open(Tag.Path); h.Class("ch-layer"u8); h.Class("ch-line"u8); h.Class(SeriesClass(s)); if (dash) h.Class("ch-dash"u8); if (faint) h.Class("ch-faint"u8);
        h.Set(DataKey, s.ToString(CultureInfo.InvariantCulture)); h.Set(Attr.D, sb.ToString()); h.Close(Tag.Path);
    }

    private void WriteLayers(ref Html h, double top, int n)
    {
        var xs = new double[n];
        for (var i = 0; i < n; i++) xs[i] = n == 1 ? 50 : (double)i / (n - 1) * 100;
        var baseline = new double[n];
        var lower = new (double X, double Y)[n == 1 ? 2 : n];
        var upper = new (double X, double Y)[n == 1 ? 2 : n];
        for (var s = 0; s < series.Count; s++)
        {
            for (var i = 0; i < n; i++)
            {
                var low = baseline[i];
                baseline[i] += points[i].Values[s];
                if (n == 1) { lower[0] = (0, 100 - low / top * 100); lower[1] = (100, lower[0].Y); upper[0] = (0, 100 - baseline[i] / top * 100); upper[1] = (100, upper[0].Y); }
                else { lower[i] = (xs[i], 100 - low / top * 100); upper[i] = (xs[i], 100 - baseline[i] / top * 100); }
            }
            h.Open(Tag.Path); h.Class("ch-layer"u8); h.Class(SeriesClass(s)); h.Set(DataKey, s.ToString(CultureInfo.InvariantCulture)); h.Set(DataValues, string.Join(',', Enumerable.Range(0, n).Select(i => points[i].Values[s].ToString("R", CultureInfo.InvariantCulture)))); h.Set(Attr.D, ChartMath.LayerPath(upper, lower)); h.Close(Tag.Path);
        }
    }

    /// <summary>The bars: for every point a group of bars, one per series in the order of the series; a vertical bar grows from the bottom, a horizontal one from the left. A value of nought has no bar.</summary>
    private void WriteBars(ref Html h, double top, int n, bool horizontal)
    {
        for (var i = 0; i < n; i++)
            for (var s = 0; s < series.Count; s++)
            {
                var length = ChartMath.BarLength(points[i].Values[s], top);
                if (length <= 0) continue;
                var (start, size) = ChartMath.BarSlot(i, n, s, series.Count);
                h.Open(Tag.Rect); h.Class("ch-layer"u8); h.Class("ch-bar"u8); h.Class(SeriesClass(s)); h.Set(DataKey, s.ToString(CultureInfo.InvariantCulture));
                if (horizontal) { h.Set(Attr.X, "0"); h.Set(Attr.Y, ChartMath.Num(start)); h.Set(Attr.Width, ChartMath.Num(length)); h.Set(Attr.Height, ChartMath.Num(size)); }
                else { h.Set(Attr.X, ChartMath.Num(start)); h.Set(Attr.Y, ChartMath.Num(100 - length)); h.Set(Attr.Width, ChartMath.Num(size)); h.Set(Attr.Height, ChartMath.Num(length)); }
                h.Close(Tag.Rect);
            }
    }

    // every value in a table that a screen reader can read and the script of the tip reads too: already formatted, in the language of the request
    private void WriteData(ref Html h, Func<double, string> format)
    {
        h.Open(Tag.Table); h.Class("sr-only"u8); h.Class("ch-data"u8);
        h.Open(Tag.Thead); h.Open(Tag.Tr); h.Open(Tag.Th); h.Close(Tag.Th);
        for (var s = 0; s < series.Count; s++) { h.Open(Tag.Th); h.Set(Attr.Scope, "col"); h.Set(DataSeries, series[s].BandTo >= 0 ? "w-band" : SeriesClass(s)["ch-s".Length..]); series[s].WriteName(ref h); h.Close(Tag.Th); }
        if (series.Count > 1 && Kind == ChartKind.Area) { h.Open(Tag.Th); h.Set(Attr.Scope, "col"); h.Flag(DataTotal); h.T("chart.total"); h.Close(Tag.Th); }
        h.Close(Tag.Tr); h.Close(Tag.Thead);
        h.Open(Tag.Tbody);
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            h.Open(Tag.Tr);
            h.Open(Tag.Th); h.Set(Attr.Scope, "row"); if (p.TitleKey is not null) { if (p.TitleValues is { Length: > 0 } values) h.AttrT(DataTitle, p.TitleKey, values); else h.AttrT(DataTitle, p.TitleKey); }
            else if (p.Title is not null) h.Set(DataTitle, p.Title);
            if (Days is { } days && days[i].Length > 0) h.Set(DataDay, days[i]);
            h.Text(p.Label); h.Close(Tag.Th);
            double sum = 0;
            foreach (var v in p.Values) { sum += v; h.Open(Tag.Td); h.Text(double.IsNaN(v) ? "–" : format(v)); h.Close(Tag.Td); }
            if (series.Count > 1 && Kind == ChartKind.Area) { h.Open(Tag.Td); h.Text(format(sum)); h.Close(Tag.Td); }
            h.Close(Tag.Tr);
        }
        h.Close(Tag.Tbody); h.Close(Tag.Table);
    }
}
