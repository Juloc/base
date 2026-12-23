namespace Base.Ui;

/// <summary>The colour of the icon tile of a <see cref="StateHero"/>; the words say the state, the tone only colours the tile.</summary>
public enum StateTone { Accent, Ok, Warn, Danger, Neutral }

/// <summary>
/// A large card that says one state in words: an icon tile, the state as one sentence (<c>role="status"</c>), one line of why and, under them, any part the app gives (a <see cref="DayBar"/>). The sentence and the line are the app's words
/// (encoded); the server writes the card from the state.
/// </summary>
/// <param name="state">"Asleep since 10:44".</param>
/// <param name="why">"Wakes at 18:00 (end of work)"; empty keeps the line.</param>
/// <param name="body">What stands under the two lines; null: nothing.</param>
public sealed class StateHero(string state, string why, IComponent? body = null) : IComponent
{
    /// <summary>The symbol of the tile; one the icon set lacks is drawn as the info sign.</summary>
    public string Symbol { get; init; } = "info";

    /// <summary>The colour of the tile.</summary>
    public StateTone Tone { get; init; } = StateTone.Accent;

    public void Write(ref Html h)
    {
        h.Use("c/StateHero.css");
        h.Open(Tag.Section); h.Class("card"u8); h.Class("shero"u8);
        h.Open(Tag.Div); h.Class("shero-head"u8);
        h.Open(Tag.Span); h.Class("shero-mark"u8); h.Class(Tone switch { StateTone.Ok => "shero-ok", StateTone.Warn => "shero-warn", StateTone.Danger => "shero-danger", StateTone.Neutral => "shero-neutral", _ => "shero-accent" });
        h.Set(Attr.AriaHidden, "true"); Icon.Write(ref h, IconSprite.Has(Symbol) ? Symbol : "info"); h.Close(Tag.Span);
        h.Open(Tag.Div); h.Class("shero-text"u8);
        h.Open(Tag.Div); h.Class("shero-state"u8); h.Set(Attr.Role, "status"); h.Text(state); h.Close(Tag.Div);
        h.Open(Tag.Div); h.Class("shero-why"u8); h.Text(string.IsNullOrEmpty(why) ? "\u00a0" : why); h.Close(Tag.Div);
        h.Close(Tag.Div);
        h.Close(Tag.Div);
        body?.Write(ref h);
        h.Close(Tag.Section);
    }
}
