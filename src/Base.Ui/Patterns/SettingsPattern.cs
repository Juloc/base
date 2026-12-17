namespace Base.Ui;

/// <summary>One area of the settings: its address key, the title and the one line, its icon and its fields (the form controls of the area).</summary>
public sealed record SettingsArea(string Key, string TitleKey, string SubKey, string Icon, IReadOnlyList<IComponent> Fields);

/// <summary>
/// SPIKE of the pattern "settings" (named <c>SettingsSection</c> in the plan; <c>SettingsPattern</c> here because <c>Base.Web.Settings.SettingsSection</c> is taken). The app gives the areas, each with its fields; base fixes the sidebar of
/// areas beside the section on a wide screen (UI-12), the list of areas and then the section with a way back on a phone, a column of at most 720 px (UI-27) and ONE save per area (UI-26). <paramref name="current"/> is the area that is
/// open (null: the list on a phone, the first area wide). Made of <see cref="SettingsAreas"/> rows (<c>area-list</c>), <see cref="Card"/>, <see cref="Form"/>, <see cref="LinkButton"/>.
/// </summary>
public sealed class SettingsPattern(IReadOnlyList<SettingsArea> areas, string? current, string basePath, string saveAction) : IComponent, IPatternBar
{
    private const string FormId = "pattern-settings-form";
    public ActionBar Bar => new(null, null, new Button("common.save", ButtonKind.Primary) { FormId = FormId, IconName = Ic.Check });
    public bool BarMoved { private get; set; }

    public void Write(ref Html h)
    {
        var open = areas.FirstOrDefault(a => a.Key == current);
        var shown = open ?? areas[0];
        h.Open(Tag.Div); h.Class("pat-settings"u8); h.Class(open is null ? "is-list"u8 : "is-section"u8);
        h.Open(Tag.Nav); h.Class("area-list"u8); h.AttrT(Attr.AriaLabel, "settings.title");
        foreach (var a in areas)
        {
            h.Open(Tag.A); h.Class("area-item"u8); h.Set(Attr.Href, basePath + "?area=" + a.Key); if (a.Key == shown.Key) h.Set(Attr.AriaCurrent, "page");
            h.Open(Tag.Span); h.Class("area-mark"u8); Icon.Write(ref h, a.Icon); h.Close(Tag.Span);
            h.Open(Tag.Span); h.Class("area-text"u8); h.Open(Tag.B); h.T(a.TitleKey); h.Close(Tag.B); h.Open(Tag.Span); h.T(a.SubKey); h.Close(Tag.Span); h.Close(Tag.Span);
            Icon.Write(ref h, Ic.Right);
            h.Close(Tag.A);
        }
        h.Close(Tag.Nav);
        h.Open(Tag.Div); h.Class("pat-section"u8); h.Class("stack"u8);
        new El(Tag.Div, new LinkButton(basePath, "common.back", ButtonKind.Quiet) { IconName = Ic.Left }).Class("pat-back").Write(ref h);
        const string id = FormId;
        if (!BarMoved) Bar.Write(ref h);
        new Card(shown.TitleKey, new Form(saveAction, [.. shown.Fields]) { Id = id }).Write(ref h);
        h.Close(Tag.Div);
        h.Close(Tag.Div);
    }
}
