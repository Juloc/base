namespace Base.Ui;

/// <summary>
/// One tile of a set (a download client, a service): row 1 the round icon tile (<see cref="Lead"/>) at the start and a <see cref="Mark"/> (a badge, any small part) at the end, row 2 the value, big, row 3 the name, row 4 a small second line
/// (<see cref="Sub"/>), row 5 an optional mini graph (<see cref="Spark"/>). It is the card material; with <see cref="Href"/> the whole tile is one link named by its name. Texts the app gives are written encoded.
/// </summary>
public sealed class StatTile(string icon, string value) : IComponent
{
    /// <summary>The tone of the icon tile as <see cref="Lead"/> knows it (<c>f</c>, <c>c</c>, <c>d</c>); null: the plain tile.</summary>
    public string? Tone { get; init; }

    /// <summary>The tag at the end of the first row (<c>Badge</c>, <c>StateTag</c>, any small component); null: none.</summary>
    public IComponent? Mark { get; init; }

    /// <summary>The name as a text key (row 3).</summary>
    public string? LabelKey { get; init; }

    /// <summary>The name as a ready text of the app's own (a name from data), encoded when written; wins over <see cref="LabelKey"/>.</summary>
    public string? LabelText { get; init; }

    /// <summary>A small second line under the name ("1 active, 0 waiting"), encoded; null: none.</summary>
    public string? Sub { get; init; }

    /// <summary>The values of the mini graph, full width of the tile; null or empty: none is written.</summary>
    public IReadOnlyList<double>? Spark { get; init; }

    /// <summary>What the graph shows, for a screen reader ("Speed of the last hour: 1 to 9 MB/s"); without it the graph is decoration.</summary>
    public string? SparkLabel { get; init; }

    /// <summary>The whole tile is one link to this address, named by its name.</summary>
    public string? Href { get; init; }

    /// <summary>The chosen tile of a set: a <c>selected</c> class, and <c>aria-current="true"</c> when the tile is a link, so it is not the colour alone.</summary>
    public bool Selected { get; init; }

    public void Write(ref Html h)
    {
        var link = Href is not null;
        h.Open(link ? Tag.A : Tag.Div); h.Class("stat-tile"u8); if (Selected) h.Class("selected"u8);
        string? nameId = null;
        if (link)
        {
            h.Set(Attr.Href, Href!);
            if (Selected) h.Set(Attr.AriaCurrent, "true");
            if (LabelText is not null || LabelKey is not null) { nameId = "st" + (++h.RowSeq); h.Set(Attr.AriaLabelledBy, nameId); }
        }
        h.Open(Tag.Div); h.Class("st-top"u8);
        new Lead(icon, Tone).Write(ref h);
        if (Mark is { } mark) { h.Open(Tag.Span); h.Class("st-mark"u8); mark.Write(ref h); h.Close(Tag.Span); }
        h.Close(Tag.Div);
        h.Open(Tag.Span); h.Class("st-value"u8); h.Text(value); h.Close(Tag.Span);
        h.Open(Tag.Span); h.Class("st-name"u8); if (nameId is not null) h.Set(Attr.Id, nameId);
        if (LabelText is not null) h.Text(LabelText); else if (LabelKey is not null) h.T(LabelKey);
        h.Close(Tag.Span);
        if (Sub is not null) { h.Open(Tag.Span); h.Class("st-sub"u8); h.Text(Sub); h.Close(Tag.Span); }
        if (Spark is { Count: > 0 } values) { h.Open(Tag.Div); h.Class("st-spark"u8); new Base.Ui.Spark(values) { Label = SparkLabel }.Write(ref h); h.Close(Tag.Div); }
        h.Close(link ? Tag.A : Tag.Div);
    }
}

/// <summary>The tiles of a set (<see cref="StatTile"/>) as a list in a grid: as many in a row as fit (least width 14 rem), one column on a phone. The list has a name for a screen reader.</summary>
public sealed class StatTiles(string labelKey, params StatTile[] tiles) : IComponent
{
    public void Write(ref Html h)
    {
        h.Open(Tag.Ul); h.Class("stat-tiles"u8); h.AttrT(Attr.AriaLabel, labelKey);
        foreach (var tile in tiles) { h.Open(Tag.Li); tile.Write(ref h); h.Close(Tag.Li); }
        h.Close(Tag.Ul);
    }
}
