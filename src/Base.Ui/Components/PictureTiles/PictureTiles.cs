namespace Base.Ui;

/// <summary>
/// One tile of <see cref="PictureTiles"/>: <paramref name="Href"/> where it leads, <paramref name="Src"/> its picture (a path of THIS server, KIT-04), the <paramref name="Title"/> and the quiet <paramref name="Line"/> on it.
/// </summary>
public sealed record PictureTile(string Href, string Src, string Title, string Line);

/// <summary>
/// Tiles with a picture, a title and a quiet line on it (decision 931), each one link: two in a row on a phone, four from 1800 px, else as many as fit from 230 px. The picture is decoration (the title and line name the link) and lazy.
/// Addresses are checked when the part is made: <see cref="PictureTile.Src"/> a path of this server, <see cref="PictureTile.Href"/> no other scheme than http, https and mailto.
/// </summary>
public sealed class PictureTiles : IComponent
{
    private static readonly Attr Loading = Attr.Of("loading"), Decoding = Attr.Of("decoding");
    private readonly PictureTile[] _tiles;

    public PictureTiles(params PictureTile[] tiles)
    {
        foreach (var tile in tiles)
        {
            if (!Base.Service.RequestChecks.IsOwnImagePath(tile.Src)) throw new ArgumentException("The picture of a tile is a path of this server (KIT-04).", nameof(tiles));
            if (!Html.IsSafeUrl(tile.Href)) throw new ArgumentException("The address of a tile has a scheme that is not allowed (only relative, http, https and mailto).", nameof(tiles));
            if (string.IsNullOrWhiteSpace(tile.Title)) throw new ArgumentException("Every tile has a title.", nameof(tiles));
        }
        _tiles = tiles;
    }

    public void Write(ref Html h)
    {
        if (_tiles.Length == 0) return;
        h.Use("c/PictureTiles.css");
        h.Open(Tag.Ul); h.Class("picture-tiles"u8);
        foreach (var tile in _tiles)
        {
            h.Open(Tag.Li);
            h.Open(Tag.A); h.Class("picture-tile"u8); h.Set(Attr.Href, tile.Href);
            h.Open(Tag.Img); h.Class("picture-tile-img"u8); h.Set(Attr.Src, tile.Src); h.Set(Attr.Alt, ""); h.Set(Loading, "lazy"); h.Set(Decoding, "async"); h.Close(Tag.Img);
            h.Open(Tag.Span); h.Class("picture-tile-text"u8);
            h.Open(Tag.B); h.Text(tile.Title); h.Close(Tag.B);
            h.Text(" ");
            h.Open(Tag.Span); h.Class("picture-tile-line"u8); h.Text(tile.Line); h.Close(Tag.Span);
            h.Close(Tag.Span);
            h.Close(Tag.A);
            h.Close(Tag.Li);
        }
        h.Close(Tag.Ul);
    }
}
