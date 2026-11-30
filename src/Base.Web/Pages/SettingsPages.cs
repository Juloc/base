using System.Text.Json;
using Base.Accounts;
using Base.Core;
using Base.Service;
using Base.Ui;
using Base.Web.Settings;

namespace Base.Web.Pages;

/// <summary>
/// The person's own appearance, the settings every app has (0.x: <c>appearanceCard()</c>): light or dark, the colour of their own and the language. It is ONE form that posts to <c>/settings/appearance</c> and leads back to the page that
/// shows the card (<paramref name="next"/>, a path of this server) with a hint, in the new language and light from the first byte. An app puts the card on its own settings page; the page of the base (<c>/settings/appearance</c>) shows it alone.
/// </summary>
/// <param name="state">The state of the form of the page that shows the card (<c>Page.Form</c>), for the entered values and the errors.</param>
/// <param name="scheme">The person's choice now: <c>auto</c>, <c>light</c> or <c>dark</c>.</param>
/// <param name="language">The person's choice now: <c>de</c>, <c>en</c> or <c>system</c>.</param>
/// <param name="accent">The person's own colour <c>#rrggbb</c>, or empty for the app's own.</param>
/// <param name="next">Where the form leads back to after a save.</param>
public sealed class AppearanceCard(FormState state, string scheme, string language, string accent, string next) : IComponent
{
    public const string Address = "/settings/appearance";

    /// <summary>Where the form posts: the base's own address. The catalogue shows the card with an address of its own, so that trying it saves nothing.</summary>
    public string Action { get; init; } = Address;

    /// <summary>The card for the person of a request: their current choices are the starting values.</summary>
    public static AppearanceCard For(Caller caller, FormState state, string next) => new(state, caller.Theme, caller.Language, caller.Accent ?? "", next);

    private static readonly Choice[] Schemes = [new("auto", "settings.scheme_auto", Ic.Monitor), new("light", "settings.scheme_light", Ic.Sun), new("dark", "settings.scheme_dark", Ic.Moon)];
    private static readonly Choice[] Languages = [new("de", "lang.de"), new("en", "lang.en"), new("system", "lang.system")];

    public void Write(ref Html h) =>
        new Card("settings.appearance",
            new Form(Action,
                new HiddenField("next", RequestChecks.LocalOrNull(next) ?? Address),
                new FormSegmented("scheme", "settings.scheme", state, Schemes, scheme),
                new ColorChoice("settings.accent", "settings.accent_hint", state, accent),
                new FormSelect("lang", "settings.language", state, Languages, language) { Dropdown = true },
                new El(Tag.Div, new Button("common.save")).Class("form-actions"))).Write(ref h);
}

/// <summary>
/// The page of the base that shows <see cref="AppearanceCard"/> alone, and the address the card posts to. Any signed-in person may change their own settings, whatever the role (<see cref="Permissions.Session"/>); the values go through
/// the rules of the settings (<c>SaveSettings</c>: unknown keys and values are refused, OPS-03). A save leads back to <c>next</c> (a path of this server, else this page) with a hint.
/// </summary>
[Page(AppearanceCard.Address, Permissions.Session, MaxBody = 4096)]
internal sealed class AppearancePage(SaveSettings save) : Page
{
    private Caller _caller = null!;

    public override ValueTask Load(PageContext c)
    {
        _caller = c.Caller!;
        return ValueTask.CompletedTask;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var changes = new List<SettingChange> { SettingChange.Text("scheme", form.Get("scheme")), SettingChange.Text("lang", form.Get("lang")) };
        var accent = ColorChoice.Read(form);
        // a colour that is none is refused like any other wrong value; the app's own colour takes the setting away
        changes.Add(accent is null ? SettingChange.Text("accent", form.Get(ColorChoice.Custom)) : accent.Length == 0 ? SettingChange.Reset("accent") : SettingChange.Text("accent", accent));
        var result = await c.Run(save, new SaveSettingsInput(changes));
        return result.Ok ? PageResult.Redirect(RequestChecks.LocalOrNull(form.Get("next")) ?? AppearanceCard.Address, "settings.saved") : PageResult.From(result.Error!);
    }

    public override void Define(PageBody page) =>
        page.Title("settings.appearance").Layout("narrow stack").Add(AppearanceCard.For(_caller, Form, Form.Value("next", AppearanceCard.Address)));
}

/// <summary>
/// The settings of the installation, for whoever holds <see cref="BasePermissions.Settings"/> (the role admin always): the reverse proxies the server believes (0.x: <c>installationCard()</c>). One address or network per line; an empty
/// list takes the setting back to its default (every private network counts as a proxy). A wrong line stands at the field. A dangerous step: saving asks the administrator to confirm it is them first (AUTH-15).
/// </summary>
[Page("/settings/installation", BasePermissions.Settings, MaxBody = 8192)]
internal sealed class InstallationSettingsPage(ReadInstallationSettings read, SaveInstallationSettings save) : Page
{
    private string _proxies = "";

    public override async ValueTask Load(PageContext c)
    {
        var settings = await c.Run(read, default);
        if (!settings.Ok) { c.Fail(settings.Error!); return; }
        if (settings.Value.TryGetValue(ProxyTrust.SettingKey, out var json))
        {
            try { _proxies = string.Join('\n', JsonSerializer.Deserialize<string[]>(json) ?? []); }
            catch (JsonException) { _proxies = ""; }
        }
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var list = form.Get("proxies").Split([' ', ',', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var change = list.Length == 0 ? SettingChange.Reset(ProxyTrust.SettingKey) : new SettingChange(ProxyTrust.SettingKey, JsonSerializer.Serialize(list));
        var result = await c.Run(save, new SaveSettingsInput([change]));
        if (result.Ok) return PageResult.Redirect("/settings/installation", "settings.saved");
        // the rule refuses a line that is no address or network (or too many lines): it stands at the field in words, as the 0.x card showed it
        var error = result.Error!;
        if (error.Fields is { Count: > 0 }) error = new Error(error.Kind, error.Code, error.Message, new Dictionary<string, string> { ["proxies"] = "install.proxies_bad" });
        return PageResult.Again(error);
    }

    public override void Define(PageBody page)
    {
        page.Title("install.title").Layout("narrow stack");
        page.Add(new Card("install.title",
            new ProblemNotice(Form.Problem),
            new Form("/settings/installation",
                new FormControl("proxies", "install.proxies", Form, ControlKind.Multiline, start: _proxies).Hint("install.proxies_hint").Raw(),
                new El(Tag.Div, new Button("common.save")).Class("form-actions"))));
    }
}
