namespace Base.Ui;

/// <summary>
/// The page without a menu for practising (decision 915), over the whole window: a head (back, title and sub, the measure keys, icon actions), the sheet, a column beside it for the settings and the keys below. The page asks for <see cref="PageBody.WholeWindow"/>
/// and adds only this. The column closes with the button in the head; on a narrow or low window it is a sheet from below that the same button opens. No script: the button is a check box.
/// </summary>
public sealed class PracticeStage : IComponent
{
    /// <summary>Where the back arrow leads.</summary>
    public required string BackHref { get; init; }

    /// <summary>The name of the piece, and a second line (who wrote it): texts of the data.</summary>
    public required string Title { get; init; }
    public string? Sub { get; init; }

    public IComponent? Measures { get; init; }

    /// <summary>Icon buttons at the end of the head (a button with <c>icon-only</c>), before the settings button.</summary>
    public IComponent[] Actions { get; init; } = [];

    /// <summary>What is said right now, above the sheet (a badge and a line); a screen reader hears it change.</summary>
    public IComponent? Status { get; init; }

    public required IComponent Sheet { get; init; }

    /// <summary>The settings beside the sheet; null draws no column and no button.</summary>
    public IComponent? Side { get; init; }
    public string SideTitleKey { get; init; } = "practice.settings";

    public IComponent? Keys { get; init; }

    /// <summary>Holds the stage in a box of the page instead of the window (for the catalogue). A page never sets it.</summary>
    public bool Held { get; init; }

    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("practice"u8); if (Held) h.Class("held"u8);
        h.Open(Tag.Header); h.Class("practice-head"u8);
        h.Open(Tag.A); h.Class("btn"u8); h.Class("ghost"u8); h.Class("icon-only"u8); h.Set(Attr.Href, BackHref); h.AttrT(Attr.AriaLabel, "common.back"); h.AttrT(Attr.Title, "common.back");
        Icon.Write(ref h, Ic.Left);
        h.Close(Tag.A);
        h.Open(Tag.Div); h.Class("practice-name"u8);
        h.Open(Tag.B); h.Text(Title); h.Close(Tag.B);
        if (Sub is not null) { h.Open(Tag.Span); h.Text(Sub); h.Close(Tag.Span); }
        h.Close(Tag.Div);
        Measures?.Write(ref h);
        h.Open(Tag.Div); h.Class("practice-acts"u8);
        foreach (var a in Actions) a.Write(ref h);
        if (Side is not null)
        {
            h.Open(Tag.Label); h.Class("btn"u8); h.Class("ghost"u8); h.Class("icon-only"u8); h.Class("practice-set"u8); h.AttrT(Attr.Title, SideTitleKey);
            h.Open(Tag.Input); h.Class("sr-only"u8); h.Class("practice-toggle"u8); h.Set(Attr.Type, "checkbox"); h.AttrT(Attr.AriaLabel, SideTitleKey); h.Close(Tag.Input);
            Icon.Write(ref h, Ic.Sliders);
            h.Close(Tag.Label);
        }
        h.Close(Tag.Div);
        h.Close(Tag.Header);

        var main = Held ? Tag.Div : Tag.Main;       // one main per page: a held stage stands inside one
        h.Open(main); h.Class("practice-sheet"u8); if (!Held) h.Set(Attr.Id, "main");
        if (Status is not null) { h.Open(Tag.Div); h.Class("practice-say"u8); h.Set(Attr.AriaLive, "polite"); Status.Write(ref h); h.Close(Tag.Div); }
        Sheet.Write(ref h);
        h.Close(main);
        if (Side is not null)
        {
            h.Open(Tag.Aside); h.Class("practice-side"u8); h.AttrT(Attr.AriaLabel, SideTitleKey);
            h.Open(Tag.H2); h.Class("ct"u8); h.T(SideTitleKey); h.Close(Tag.H2);
            Side.Write(ref h);
            h.Close(Tag.Aside);
        }
        if (Keys is not null) { h.Open(Tag.Div); h.Class("practice-keys"u8); Keys.Write(ref h); h.Close(Tag.Div); }
        h.Close(Tag.Div);
    }
}
