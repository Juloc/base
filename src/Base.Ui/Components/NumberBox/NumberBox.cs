namespace Base.Ui;

/// <summary>
/// A number box (<c>numberBox()</c> of 0.x): a tonal icon square, a big number and a small label; with <paramref name="href"/> the box is a link (the list that the number counts). The value is a whole
/// number the page has already; a count a list must not make itself comes in a <see cref="Part"/> (see <see cref="Deferred"/>).
/// </summary>
public sealed class NumberBox(string icon, int value, string labelKey, string? href = null) : IComponent
{
    public void Write(ref Html h)
    {
        var tag = href is null ? Tag.Div : Tag.A;
        h.Open(tag); h.Class("number-box"u8);
        if (href is not null) h.Set(Attr.Href, href);
        h.Open(Tag.Span); h.Class("number-icon"u8); Icon.Write(ref h, icon); h.Close(Tag.Span);
        h.Open(Tag.Span); h.Class("number-text"u8);
        h.Open(Tag.Strong); h.Class("number-value"u8); h.Number(value); h.Close(Tag.Strong);
        h.Open(Tag.Span); h.Class("number-label"u8); h.T(labelKey); h.Close(Tag.Span);
        h.Close(Tag.Span);
        h.Close(tag);
    }
}

/// <summary>
/// Up to four number boxes in a row (<c>numberStrip()</c> of 0.x): a row on a wide screen, a grid of two columns on a phone, so none is hidden. The row has a name for a screen reader.
/// </summary>
public sealed class NumberStrip(string labelKey, params NumberBox[] boxes) : IComponent
{
    public void Write(ref Html h)
    {
        if (boxes.Length is 0 or > 4) throw new ArgumentException("A strip holds one to four boxes.", nameof(boxes));
        h.Open(Tag.Div); h.Class("number-strip"u8); h.Class("grid"u8); h.Set(Attr.Role, "group"); h.AttrT(Attr.AriaLabel, labelKey);
        foreach (var box in boxes) box.Write(ref h);
        h.Close(Tag.Div);
    }
}
