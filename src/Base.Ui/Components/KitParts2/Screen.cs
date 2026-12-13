namespace Base.Ui;

/// <summary>
/// A part that shows only on a phone (decision 632): a <c>span.only-phone</c> around it, hidden from 600 px up by style; no script. With <see cref="Block"/> the wrapper is a <c>div</c>. Both forms are written to the page, so a page that
/// writes the same thing twice (a three day week for a phone, a seven day week for a wide screen) writes its links and its grids in both and the style shows one.
/// </summary>
public sealed class PhoneOnly(IComponent part) : IComponent
{
    public bool Block { get; init; }

    public void Write(ref Html h)
    {
        h.Open(Block ? Tag.Div : Tag.Span); h.Class("only-phone"u8);
        part.Write(ref h);
        h.Close(Block ? Tag.Div : Tag.Span);
    }
}

/// <summary>A part that shows only on a wide screen, 600 px and up (decision 632): the counterpart of <see cref="PhoneOnly"/>, <c>only-wide</c>.</summary>
public sealed class WideOnly(IComponent part) : IComponent
{
    public bool Block { get; init; }

    public void Write(ref Html h)
    {
        h.Open(Block ? Tag.Div : Tag.Span); h.Class("only-wide"u8);
        part.Write(ref h);
        h.Close(Block ? Tag.Div : Tag.Span);
    }
}
