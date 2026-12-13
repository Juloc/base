namespace Base.Ui;

/// <summary>
/// One chip that is a choice on or off, for a GET form (a filter, "show the family"): a submit button in the look of a <see cref="Chip"/> that says its state to a screen reader (<c>aria-pressed</c>) and sends its form. When the choice is off the
/// button carries <see cref="Name"/> and the value <c>1</c>, so pressing it turns the choice on; when it is on the button carries nothing, so pressing it sends the form without the choice. It is one control (no switch with a button beside it) and
/// works without script. Put it in a <see cref="Form"/> with <see cref="Form.Get"/> (the other values of the page travel as <see cref="HiddenField"/>), or name a form that stands elsewhere with <see cref="FormId"/>.
/// </summary>
public sealed class ToggleChip(string name, string labelKey, bool on) : IComponent
{
    public string? IconName { get; init; }

    /// <summary>The id of the form this chip sends when it stands outside it.</summary>
    public string? FormId { get; init; }

    public void Write(ref Html h)
    {
        h.Open(Tag.Button); h.Class("chip"u8); if (on) h.Class("on"u8);
        h.Set(Attr.Type, "submit"); h.Set(Attr.AriaPressed, on ? "true" : "false");
        if (FormId is not null) h.Set(Attr.FormId, FormId);
        if (!on) { h.Set(Attr.NameOf, name); h.Set(Attr.Value, "1"); }
        if (IconName is not null) Icon.Write(ref h, IconName);
        h.T(labelKey);
        h.Close(Tag.Button);
    }
}
