namespace Base.Ui;

/// <summary>
/// A card that is one link, for an overview of things that have more than a name (decision 939): at the top a lead and a badge, the title as a heading, under it an optional address (a link of its own that opens in a new tab, or plain
/// text), the content (a <see cref="Meter"/>, a quiet line) and a quiet foot. The title's link covers the whole card; the address is its sibling in the markup, never inside it, and lies above it. What stands in <see cref="Content"/>
/// lies under the link, so it holds no control. Written into a <see cref="TileGrid"/>.
/// <para>Which of the two: a <see cref="ListRow"/> in a <see cref="RowList"/> with <see cref="ListVariant.Tiles"/> is a small tile of a list (lead, name, a second line, a tag), where the whole row is the link. This part is for a tile with a
/// heading, a second link and more content, on a card of its own.</para>
/// </summary>
/// <param name="href">Where the whole tile leads.</param>
/// <param name="title">The name, as text from the data (encoded).</param>
public sealed class LinkTile(string href, string title) : IComponent
{
    public IComponent? Lead { get; init; }
    public IComponent? Badge { get; init; }

    /// <summary>The line under the title in fixed width (a host name); null for none. A link when <see cref="AddressHref"/> is set, else quiet plain text.</summary>
    public string? Address { get; init; }

    /// <summary>Where <see cref="Address"/> leads, opened in a new tab.</summary>
    public string? AddressHref { get; init; }

    public IReadOnlyList<IComponent> Content { get; init; } = [];

    /// <summary>The quiet line at the foot ("changed yesterday").</summary>
    public IComponent? Foot { get; init; }

    public void Write(ref Html h)
    {
        h.Open(Tag.Section); h.Class("card"u8); h.Class("pad"u8); h.Class("stack"u8); h.Class("dd"u8);
        if (Lead is not null || Badge is not null)
        {
            h.Open(Tag.Div); h.Class("cluster"u8); h.Class("between"u8);
            Lead?.Write(ref h);
            Badge?.Write(ref h);
            h.Close(Tag.Div);
        }

        h.Open(Tag.H2); h.Class("tile-title"u8);
        h.Open(Tag.A); h.Class("media-link"u8); h.Set(Attr.Href, href); h.Text(title); h.Close(Tag.A);
        h.Close(Tag.H2);

        if (Address is not null)
        {
            h.Open(Tag.Div);
            if (AddressHref is not null)
            {
                h.Class("dd"u8);     // positioned and later in the card: above the stretched link
                h.Open(Tag.A); h.Class("rn"u8); h.Class("mono"u8); h.Set(Attr.Href, AddressHref); h.NewTab(); h.Text(Address); h.Close(Tag.A);
            }
            else
            {
                h.Open(Tag.Span); h.Class("rn"u8); h.Class("mono"u8); h.Class("muted"u8); h.Text(Address); h.Close(Tag.Span);
            }
            h.Close(Tag.Div);
        }

        foreach (var c in Content) c.Write(ref h);
        if (Foot is not null) { h.Open(Tag.Span); h.Class("rm"u8); Foot.Write(ref h); h.Close(Tag.Span); }
        h.Close(Tag.Section);
    }
}

/// <summary>A grid of tiles (<see cref="LinkTile"/>) that takes as many beside each other as fit: one column on a phone, more the wider the screen is. Style only, no script.</summary>
public sealed class TileGrid : IComponent
{
    private readonly IEnumerable<IComponent> _tiles;

    public TileGrid(params IComponent[] tiles) => _tiles = tiles;

    public TileGrid(IEnumerable<IComponent> tiles) => _tiles = tiles;

    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("tile-grid"u8);
        foreach (var t in _tiles) t.Write(ref h);
        h.Close(Tag.Div);
    }
}
