namespace Base.Ui;

/// <summary>One field of a form pattern: its key in the post, the label key, how to read its start value from the model, and the kind. A switch reads a bool.</summary>
public sealed record FormField<T>(string Name, string LabelKey, Func<T, string> Start, ControlKind Kind = ControlKind.Text, int MaxLength = 0)
{
    public bool IsSwitch { get; init; }
    public string? HintKey { get; init; }

    public static FormField<T> Switch(string name, string labelKey, Func<T, bool> on, string? hintKey = null) =>
        new(name, labelKey, m => on(m) ? "1" : "") { IsSwitch = true, HintKey = hintKey };

    internal IComponent Control(T model, FormState state) => IsSwitch
        ? new FormSwitch(Name, LabelKey, state, Start(model) == "1", HintKey)
        : new FormControl(Name, LabelKey, state, Kind, MaxLength, Start(model));
}

/// <summary>
/// SPIKE of the pattern "edit dialog": the default for every edit. The app gives the fields (key, label, rule) and the size; base fixes one column, ONE save (UI-26) and the problems at the field (a failed <see cref="FormState"/>). Small
/// (a few fields) or large (a whole definition, two columns of <see cref="DialogCols"/>); full screen on a phone like a window. Made of <see cref="DialogCard"/>, <see cref="Form"/>, <see cref="FormControl"/>, <see cref="Button"/>.
/// </summary>
public sealed class FormDialog<T>(string titleKey, T model, IReadOnlyList<FormField<T>> fields, string action, string closeHref) : IComponent
{
    /// <summary>A large dialog (940 px wide; two columns when there are many fields). False: small (480 px).</summary>
    public bool Large { get; init; }
    public FormState State { get; init; } = FormState.Empty;
    public string SaveKey { get; init; } = "common.save";

    /// <summary>The dialog stands over the page it was asked from (<see cref="DialogCard.Over"/>), the page dimmed behind it.</summary>
    public bool Over { get; init; }

    /// <summary>The address that asks before deleting (a confirm dialog); null: the dialog has no Delete.</summary>
    public string? DeleteHref { get; init; }

    public void Write(ref Html h)
    {
        const string id = "pattern-dialog-form";
        var controls = fields.Select(f => f.Control(model, State)).ToArray();
        IComponent[] content = Large && controls.Length > 3
            ? [new DialogCols(controls[..((controls.Length + 1) / 2)], controls[((controls.Length + 1) / 2)..])]
            : controls;
        new DialogCard(titleKey, closeHref,
            [new Form(action, content) { Id = id }],
            DeleteHref is null ? [] : [new LinkButton(DeleteHref, "common.delete", ButtonKind.QuietDanger) { IconName = Ic.Trash, Dialog = true }],
            [new LinkButton(closeHref, "common.cancel", ButtonKind.Quiet) { IconName = Ic.X }, new Button(SaveKey, ButtonKind.Primary) { FormId = id, IconName = Ic.Check }],
            Large ? 'l' : 's') { FullOnPhone = true, Over = Over }.Write(ref h);
    }
}

/// <summary>
/// SPIKE of the pattern "form page", only for complex, long work (a dialog is the default): the same fields and rules as <see cref="FormDialog{T}"/> in one column on a page of its own, one save in the top bar (UI-26) and a way back.
/// Made of <see cref="Card"/>, <see cref="Form"/>, <see cref="FormControl"/>, <see cref="ActionBar"/>.
/// </summary>
public sealed class FormPage<T>(T model, IReadOnlyList<FormField<T>> fields, string action, string backHref) : IComponent, IPatternBar
{
    private const string FormId = "pattern-page-form";
    public ActionBar Bar => new(null, null, new LinkButton(backHref, "common.cancel", ButtonKind.Quiet) { IconName = Ic.X }, new Button(SaveKey, ButtonKind.Primary) { FormId = FormId, IconName = Ic.Check });
    public bool BarMoved { private get; set; }

    public FormState State { get; init; } = FormState.Empty;
    public string? NoteKey { get; init; }
    public string SaveKey { get; init; } = "common.save";

    public void Write(ref Html h)
    {
        const string id = FormId;
        h.Open(Tag.Div); h.Class("stack"u8);
        if (!BarMoved) Bar.Write(ref h);
        if (NoteKey is not null) Notice.Info(NoteKey).Write(ref h);
        new Card(null, new Form(action, fields.Select(f => f.Control(model, State)).ToArray()) { Id = id }).Write(ref h);
        h.Close(Tag.Div);
    }
}
