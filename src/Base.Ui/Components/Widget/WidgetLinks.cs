namespace Base.Ui;

/// <summary>
/// The whole tile of a <see cref="Widget"/> as one link (<c>wg-link</c>), opened in a new tab: the desk's frame may not navigate the desk, and a link in the same tab would open the page inside the tile. The content holds no link or control.
/// With rows that lead elsewhere, <see cref="WidgetRows"/>.
/// </summary>
public sealed class WidgetLink(string href, params IComponent[] content) : IComponent
{
    /// <summary>What stands beside the content at its right (a <see cref="Ring"/>); the content then takes the room that is left.</summary>
    public IComponent? Aside { get; init; }

    public void Write(ref Html h)
    {
        h.Open(Tag.A); h.Class("wg-link"u8); h.Set(Attr.Href, href); h.NewTab();
        if (Aside is not null) { h.Open(Tag.Div); h.Class("row"u8); h.Open(Tag.Div); h.Class("g"u8); }
        foreach (var c in content) c.Write(ref h);
        if (Aside is not null) { h.Close(Tag.Div); Aside.Write(ref h); h.Close(Tag.Div); }
        h.Close(Tag.A);
    }
}

/// <summary>One row of <see cref="WidgetRows"/>: where it leads, its name (text from the data) and a badge at its right.</summary>
public sealed record WidgetRow(string Href, string Name, IComponent? Badge = null);

/// <summary>
/// A widget's tile with a few rows that lead elsewhere (decision 939): <paramref name="head"/> names the tile and its link covers what the rows leave free; each row is a link of its own above it. All links open in a new tab. A name too long
/// for its row is cut with "…". At most <see cref="MaxRows"/> rows: a widget does not scroll.
/// </summary>
public sealed class WidgetRows(string href, IComponent head, params WidgetRow[] rows) : IComponent
{
    public const int MaxRows = 6;

    public void Write(ref Html h)
    {
        if (rows.Length > MaxRows) throw new ArgumentException($"A widget holds at most {MaxRows} rows.", nameof(rows));
        h.Open(Tag.Div); h.Class("wg-link"u8);
        h.Open(Tag.A); h.Class("media-link"u8); h.Class("rm"u8); h.Set(Attr.Href, href); h.NewTab(); head.Write(ref h); h.Close(Tag.A);
        foreach (var row in rows)
        {
            h.Open(Tag.A); h.Class("line"u8); h.Class("dd"u8); h.Class("media-link"u8); h.Set(Attr.Href, row.Href); h.NewTab();
            h.Open(Tag.Span); h.Class("g"u8); h.Class("rn"u8); h.Text(row.Name); h.Close(Tag.Span);
            row.Badge?.Write(ref h);
            h.Close(Tag.A);
        }
        h.Close(Tag.Div);
    }
}
