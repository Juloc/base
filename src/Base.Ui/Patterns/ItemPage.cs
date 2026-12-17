namespace Base.Ui;

/// <summary>One fact of an <see cref="ItemPage{T}"/>: a label (text key) and the value (any component: text, a badge, a date).</summary>
public sealed record Fact(string LabelKey, IComponent Value);

/// <summary>One more section of an item page (a note, the files): a card with a title key.</summary>
public sealed record ItemSection(string? TitleKey, IComponent Body);

/// <summary>
/// SPIKE of the pattern "item": the app gives the facts, the sections and the actions; base fixes the order: facts on top, the sections, then the actions in ONE row (UI-22), the main one first and Delete set apart at the right,
/// asking through a confirm dialog (CONFIRM-01). Editing one field is a dialog (<see cref="FormDialog{T}"/>). Made of <see cref="Card"/>, <see cref="Badge"/>, <see cref="LinkButton"/>.
/// </summary>
public sealed class ItemPage<T>(T item, Func<T, IEnumerable<Fact>> facts, string editHref, string mainKey, string mainIcon, string mainHref, string deleteHref) : IComponent
{
    public IReadOnlyList<ItemSection> Sections { get; init; } = [];

    /// <summary>Where the way back leads (the list this item came from); the item page always has one.</summary>
    public string BackHref { get; init; } = "/";

    private sealed class FactList(IEnumerable<Fact> facts) : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Dl); h.Class("facts"u8);
            foreach (var f in facts)
            {
                h.Open(Tag.Dt); h.T(f.LabelKey); h.Close(Tag.Dt);
                h.Open(Tag.Dd); f.Value.Write(ref h); h.Close(Tag.Dd);
            }
            h.Close(Tag.Dl);
        }
    }

    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("stack"u8);
        new El(Tag.Div, new LinkButton(BackHref, "common.back", ButtonKind.Quiet) { IconName = Ic.Left }).Class("pat-back").Write(ref h);
        new Card(null, new FactList(facts(item))).Write(ref h);
        foreach (var s in Sections) new Card(s.TitleKey, s.Body).Write(ref h);
        new El(Tag.Div,
            new LinkButton(editHref, "common.edit", ButtonKind.Outline) { IconName = Ic.Edit, Dialog = true },
            new LinkButton(mainHref, mainKey, ButtonKind.Primary) { IconName = mainIcon },
            new LinkButton(deleteHref, "common.delete", ButtonKind.QuietDanger) { IconName = Ic.Trash, Dialog = true }).Class("cluster").Class("actions-row").Write(ref h);
        h.Close(Tag.Div);
    }
}
