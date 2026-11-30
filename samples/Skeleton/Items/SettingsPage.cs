using Base.Core;
using Base.Service;
using Base.Ui;
using Base.Web.Settings;

namespace Skeleton.Items;

/// <summary>
/// The person's settings of the start app: appearance (light or dark, the colour of their own, the language) and the one setting of the list. Each card is a form of its own that the browser sends; a save writes
/// the person's settings through <see cref="SaveSettings"/> (one transaction) and leads back here with a hint, in the new language and light from the first byte. The account, devices and people pages are
/// the next step of 1.0. Any signed-in person may change their own settings, whatever the role.
/// </summary>
[Page("/settings", Permissions.Session, MaxBody = 4096)]
public sealed class SettingsPage(ReadListSettings readList, SaveSettings save) : Page
{
    private bool _hideDone;
    private string _scheme = Caller.DefaultTheme, _language = Caller.DefaultLanguage, _accent = "";

    public override async ValueTask Load(PageContext c)
    {
        _scheme = c.Caller!.Theme;
        _language = c.Caller.Language;
        _accent = c.Caller.Accent ?? "";
        var result = await c.Run(readList, default);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _hideDone = result.Value;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var changes = new List<SettingChange>();
        if (form.Get("list") == "1") changes.Add(SettingChange.Flag("items.hideDone", form.Get("hideDone") == "1"));
        else
        {
            changes.Add(SettingChange.Text("scheme", form.Get("scheme")));
            changes.Add(SettingChange.Text("lang", form.Get("lang")));
            var accent = ColorChoice.Read(form);
            // a colour that is none is refused like any other wrong value; the app's own colour takes the setting away
            changes.Add(accent is null ? SettingChange.Text("accent", form.Get(ColorChoice.Custom)) : accent.Length == 0 ? SettingChange.Reset("accent") : SettingChange.Text("accent", accent));
        }
        var result = await c.Run(save, new SaveSettingsInput(changes));
        return result.Ok ? PageResult.Redirect("/settings", "hint.saved") : PageResult.From(result.Error!);
    }

    public override void Define(PageBody page)
    {
        Choice[] schemes = [new("auto", "settings.scheme_auto", Ic.Monitor), new("light", "settings.scheme_light", Ic.Sun), new("dark", "settings.scheme_dark", Ic.Moon)];
        Choice[] languages = [new("de", "lang.de"), new("en", "lang.en"), new("system", "lang.system")];
        page.Title("settings.title").Layout("columns");
        page.Add(new Card("settings.appearance",
            new Form("/settings",
                new FormSegmented("scheme", "settings.scheme", Form, schemes, _scheme),
                new ColorChoice("settings.accent", "settings.accent_hint", Form, _accent),
                new FormSelect("lang", "settings.language", Form, languages, _language) { Dropdown = true },
                new El(Tag.Div, new Button("common.save")).Class("form-actions"))));
        page.Add(new Card("settings.list",
            new Form("/settings",
                new HiddenField("list", "1"),
                new FormSwitch("hideDone", "items.hide_done", Form, _hideDone, "settings.hide_done_hint"),
                new El(Tag.Div, new Button("common.save")).Class("form-actions"))));
    }
}
