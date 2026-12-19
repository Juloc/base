using System.Globalization;

namespace Base.Ui;

/// <summary>
/// A share chart drawn on the server: a ring (or a full pie with <see cref="Pie"/>) of arcs, one per part, in the category colours, raised from the card, with the total in the middle and a legend that lists every part with its value and its share.
/// Hover or focus on a legend line dims the other arcs (no script); each arc has its name and value as a tip. A sentence for a screen reader names every part. <see cref="Under"/> takes the data selector, as on <see cref="Chart"/>.
/// </summary>
/// <param name="id">The id on its page (the script swaps the chart by it).</param>
/// <param name="parts">The parts: name and colour (<see cref="ChartSeries"/>).</param>
/// <param name="values">One value per part, in the same order; a value of nought or less has no arc.</param>
public sealed class Donut(string id, IReadOnlyList<ChartSeries> parts, IReadOnlyList<double> values) : IComponent
{
    private static readonly Attr PathLength = Attr.Of("pathlength"), Dash = Attr.Of("stroke-dasharray"), Offset = Attr.Of("stroke-dashoffset"), DataChart = Attr.Data("chart");

    public string? TitleKey { get; init; }

    /// <summary>The text key of the small line under the total in the middle ("entries"); null for none.</summary>
    public string? CentreKey { get; init; }

    public Func<double, string>? Format { get; init; }

    /// <summary>A full pie instead of a ring.</summary>
    public bool Pie { get; init; }

    public IComponent? Under { get; init; }

    public void Write(ref Html h)
    {
        if (parts.Count == 0 || parts.Count != values.Count) throw new ArgumentException("A donut has one value per part and at least one part.", nameof(values));
        var lang = h.Texts.Language;
        var format = Format ?? (v => ChartMath.Format(v, lang));
        var total = 0.0;
        foreach (var v in values) if (v > 0) total += v;

        h.Open(Tag.Figure); h.Class("panel"u8); h.Class("chart"u8); h.Class("ch-donut"u8); h.Set(DataChart, id);
        if (TitleKey is not null) { h.Open(Tag.Figcaption); h.Class("ch-head"u8); h.Open(Tag.Strong); h.T(TitleKey); h.Close(Tag.Strong); h.Close(Tag.Figcaption); }
        h.Open(Tag.Div); h.Class("ch-donut-body"u8);

        h.Open(Tag.Div); h.Class("ch-ring"u8);
        h.Open(Tag.Svg); h.Class("ch-ring-svg"u8); if (Pie) h.Class("pie"u8); h.Set(Attr.Viewbox, "0 0 42 42"); h.Set(Attr.AriaHidden, "true"); h.Set(Attr.Focusable, "false");
        h.Open(Tag.Circle); h.Class("ch-ring-track"u8); h.Set(Attr.Cx, "21"); h.Set(Attr.Cy, "21"); h.Set(Attr.R, Pie ? "8" : "15.9"); h.Close(Tag.Circle);
        var from = 0.0;
        for (var i = 0; i < parts.Count && total > 0; i++)
        {
            if (values[i] <= 0) continue;
            var share = values[i] / total * 100;
            var gap = parts.Count > 1 && share > 2 ? 0.7 : 0;
            h.Open(Tag.Circle); h.Class("ch-arc"u8); h.Class(parts[i].ClassFor(i));
            h.Set(Attr.Cx, "21"); h.Set(Attr.Cy, "21"); h.Set(Attr.R, Pie ? "8" : "15.9"); h.Set(PathLength, "100");
            h.Set(Dash, ChartMath.Num(share - gap) + " " + ChartMath.Num(100 - share + gap)); h.Set(Offset, ChartMath.Num(-from));
            h.Open(Tag.Title); parts[i].WriteName(ref h); h.Text(": " + format(values[i])); h.Close(Tag.Title);
            h.Close(Tag.Circle);
            from += share;
        }
        h.Close(Tag.Svg);
        if (!Pie)
        {
            h.Open(Tag.Div); h.Class("ch-ring-mid"u8);
            h.Open(Tag.Strong); h.Text(format(total)); h.Close(Tag.Strong);
            if (CentreKey is not null) { h.Open(Tag.Span); h.T(CentreKey); h.Close(Tag.Span); }
            h.Close(Tag.Div);
        }
        h.Close(Tag.Div);

        h.Open(Tag.Ul); h.Class("ch-donut-legend"u8);
        for (var i = 0; i < parts.Count; i++)
        {
            h.Open(Tag.Li); h.Class("ch-dl"u8); h.Class(parts[i].ClassFor(i)); h.Set(Attr.Tabindex, "0");
            h.Open(Tag.I); h.Class("ch-swatch"u8); h.Class(parts[i].ClassFor(i)); h.Close(Tag.I);
            h.Open(Tag.Span); h.Class("ch-dl-name"u8); parts[i].WriteName(ref h); h.Close(Tag.Span);
            h.Open(Tag.Strong); h.Text(format(values[i])); h.Close(Tag.Strong);
            h.Open(Tag.Span); h.Class("ch-dl-pct"u8); h.Text(total > 0 ? Math.Round(Math.Max(0, values[i]) / total * 100).ToString("0", CultureInfo.InvariantCulture) + " %" : "0 %"); h.Close(Tag.Span);
            h.Close(Tag.Li);
        }
        h.Close(Tag.Ul);
        h.Close(Tag.Div);
        if (Under is not null) { h.Open(Tag.Div); h.Class("ch-under"u8); Under.Write(ref h); h.Close(Tag.Div); }
        h.Use("c/Chart.js");
        h.Close(Tag.Figure);
    }
}

/// <summary>
/// A calendar grid of values (a heat map): one small raised cell per day, weeks as columns, the days of a week as the seven rows (the first value is a Monday), five steps of one category colour from the quietest to the busiest, set into a hollow. Each cell has its value as a tip; the legend says "less" to "more".
/// </summary>
/// <param name="values">One value per day, the first on a Monday; the number of weeks follows.</param>
public sealed class HeatGrid(string id, IReadOnlyList<double> values) : IComponent
{
    private static readonly Attr DataChart = Attr.Data("chart");

    public string? TitleKey { get; init; }

    /// <summary>The category colour 0 to 9 of the cells (default 2, green).</summary>
    public int Colour { get; init; } = 2;

    /// <summary>The tip of a day (its date and value); null: the value alone.</summary>
    public Func<int, double, string>? Tip { get; init; }

    public IComponent? Under { get; init; }

    public void Write(ref Html h)
    {
        var max = 0.0;
        foreach (var v in values) if (v > max) max = v;
        h.Open(Tag.Figure); h.Class("panel"u8); h.Class("chart"u8); h.Class("ch-heat"u8); h.Class("ch-s" + Math.Clamp(Colour, 0, 9)); h.Set(DataChart, id);
        if (TitleKey is not null) { h.Open(Tag.Figcaption); h.Class("ch-head"u8); h.Open(Tag.Strong); h.T(TitleKey); h.Close(Tag.Strong); h.Close(Tag.Figcaption); }
        h.Open(Tag.Div); h.Class("ch-heat-scroll"u8);
        h.Open(Tag.Div); h.Class("ch-heat-grid"u8); h.Set(Attr.Role, "img"); if (TitleKey is not null) h.AttrT(Attr.AriaLabel, TitleKey);
        for (var i = 0; i < values.Count; i++)
        {
            var level = max <= 0 || values[i] <= 0 ? 0 : Math.Clamp((int)Math.Ceiling(values[i] / max * 4), 1, 4);
            h.Open(Tag.I); h.Class("ch-hc"u8); h.Class("ch-hl-" + level); h.Set(Attr.Title, Tip?.Invoke(i, values[i]) ?? ChartMath.Format(values[i], h.Texts.Language)); h.Close(Tag.I);
        }
        h.Close(Tag.Div);
        h.Close(Tag.Div);
        h.Open(Tag.Div); h.Class("ch-heat-key"u8); h.Set(Attr.AriaHidden, "true");
        h.Open(Tag.Span); h.T("chart.less"); h.Close(Tag.Span);
        for (var l = 0; l <= 4; l++) { h.Open(Tag.I); h.Class("ch-hc"u8); h.Class("ch-hl-" + l); h.Close(Tag.I); }
        h.Open(Tag.Span); h.T("chart.more"); h.Close(Tag.Span);
        h.Close(Tag.Div);
        if (Under is not null) { h.Open(Tag.Div); h.Class("ch-under"u8); Under.Write(ref h); h.Close(Tag.Div); }
        h.Use("c/Chart.js");
        h.Close(Tag.Figure);
    }
}
