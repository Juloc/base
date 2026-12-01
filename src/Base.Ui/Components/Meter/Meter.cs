namespace Base.Ui;

/// <summary>
/// A share of a total as a bar with a label (<c>meter()</c> of 0.x): "Storage 3 of 10 GB". Whole numbers: pass the unit that makes them whole (megabytes, not 3.2 gigabytes). The width is a class
/// (<c>meter-w-30</c>, whole percent, never less than <see cref="MinPercent"/> for a value above zero, so a tiny share is still seen), because a page may not write a style (SEC-02).
/// <see cref="Cat"/> (0 to 9) or <see cref="Tone"/> (<c>ok</c>, <c>warn</c>, <c>danger</c>) colours the fill; <see cref="Bare"/> is the bar alone (a cell of a table), the label is then its name for a screen reader.
/// <see cref="Text"/> is the value as words at the right (default: the percent). <c>role="meter"</c> with its numbers.
/// </summary>
public sealed class Meter(int value, int max) : IComponent
{
    private static readonly string[] Width = PartWords.Steps("meter-w");

    public string? LabelKey { get; init; }
    public string? LabelText { get; init; }
    public string? Text { get; init; }

    /// <summary>The value as words, as a text key (<c>{value}</c> and <c>{max}</c> are filled in); wins over <see cref="Text"/>.</summary>
    public string? TextKey { get; init; }
    public int? Cat { get; init; }
    public string Tone { get; init; } = "";
    public bool Bare { get; init; }
    public int MinPercent { get; init; } = 2;

    public void Write(ref Html h)
    {
        if (Tone is not ("" or "ok" or "warn" or "danger")) throw new ArgumentException("A meter has no tone '" + Tone + "' (empty, ok, warn or danger).", nameof(Tone));
        var total = max > 0 ? max : 1;
        var shown = Math.Clamp(value, 0, total);
        var share = PartWords.Percent(shown, total);
        var fill = shown > 0 ? Math.Clamp(Math.Max(MinPercent, share), 0, 100) : 0;
        h.Use("c/Meter.css");
        h.Open(Tag.Div); h.Class("meter"u8); if (Bare) h.Class("bare"u8); if (Tone.Length > 0) h.Class(Tone); if (Cat is { } cat) h.Class(PartWords.Category(cat));
        h.Set(Attr.Role, "meter"); PartWords.Attribute(ref h, Attr.AriaLabel, LabelKey, LabelText);
        h.Set(PartWords.AriaValueMin, "0"); h.Set(PartWords.AriaValueMax, PartWords.Number(total));
        h.Set(PartWords.AriaValueNow, PartWords.Number(shown));
        if (TextKey is not null) h.AttrT(PartWords.AriaValueText, TextKey, ("value", shown), ("max", total)); else h.Set(PartWords.AriaValueText, Text ?? PartWords.PercentText[share]);
        if (!Bare)
        {
            h.Open(Tag.Div); h.Class("meter-head"u8);
            if (PartWords.Has(LabelKey, LabelText)) { h.Open(Tag.Span); h.Class("meter-label"u8); PartWords.Put(ref h, LabelKey, LabelText); h.Close(Tag.Span); }
            h.Open(Tag.Span); h.Class("meter-text"u8); if (TextKey is not null) h.T(TextKey, ("value", shown), ("max", total)); else if (Text is not null) h.Text(Text); else h.Text(PartWords.PercentText[share]); h.Close(Tag.Span);
            h.Close(Tag.Div);
        }
        h.Open(Tag.Span); h.Class("meter-bar"u8);
        h.Open(Tag.I); h.Class("meter-fill"u8); h.Class(Width[fill]); h.Close(Tag.I);
        h.Close(Tag.Span);
        h.Close(Tag.Div);
    }
}
