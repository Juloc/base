namespace Base.Ui;

/// <summary>One card of a <see cref="MemoryRow"/>: the picture <paramref name="Src"/> (a path of THIS server, KIT-04), the <paramref name="Title"/> and the quiet <paramref name="Line"/> on it, and where the card leads.</summary>
public sealed record MemoryCard(string Href, string Src, string Title, string Line);

/// <summary>
/// The big picture card with up to four smaller ones above a <see cref="PhotoGrid"/> (decision 920); each card is one link. The fourth and fifth show from 1800 px, on a phone only the first one. The picture is decoration: the title and line name the link.
/// </summary>
public sealed class MemoryRow : IComponent
{
    /// <summary>The most cards; more is an <see cref="ArgumentException"/>.</summary>
    public const int MaxCards = 5;

    private readonly MemoryCard[] _cards;

    public MemoryRow(params MemoryCard[] cards)
    {
        if (cards.Length > MaxCards) throw new ArgumentException($"A memory row shows at most {MaxCards} cards.", nameof(cards));
        foreach (var card in cards)
        {
            if (!Base.Service.RequestChecks.IsOwnImagePath(card.Src)) throw new ArgumentException("The picture of a memory is a path of this server (KIT-04).", nameof(cards));
            if (!Html.IsSafeUrl(card.Href)) throw new ArgumentException("The address of a memory has a scheme that is not allowed (only relative, http, https and mailto).", nameof(cards));
            if (string.IsNullOrWhiteSpace(card.Title)) throw new ArgumentException("Every memory has a title.", nameof(cards));
        }
        _cards = cards;
    }

    public void Write(ref Html h)
    {
        if (_cards.Length == 0) return;
        h.Use("c/PhotoGrid.css");
        h.Open(Tag.Ul); h.Class("memory-row"u8);
        foreach (var card in _cards)
        {
            h.Open(Tag.Li);
            h.Open(Tag.A); h.Class("memory"u8); h.Set(Attr.Href, card.Href);
            h.Open(Tag.Img); h.Class("memory-img"u8); h.Set(Attr.Src, card.Src); h.Set(Attr.Alt, ""); h.Set(Attr.Of("decoding"), "async"); h.Close(Tag.Img);
            h.Open(Tag.Span); h.Class("memory-text"u8);
            h.Open(Tag.B); h.Text(card.Title); h.Close(Tag.B);
            h.Open(Tag.Span); h.Class("memory-line"u8); h.Text(card.Line); h.Close(Tag.Span);
            h.Close(Tag.Span);
            h.Close(Tag.A);
            h.Close(Tag.Li);
        }
        h.Close(Tag.Ul);
    }
}
