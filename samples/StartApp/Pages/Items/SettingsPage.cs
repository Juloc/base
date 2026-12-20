using Base.Core;
using Base.Service;
using Base.Ui;
using Base.Web;
using Base.Web.Pages;
using Base.Web.Settings;

namespace StartApp.Items;

/// <summary>
/// The settings of the start app: the list of areas (on a phone; a wide screen goes to the first area) and the person's own switch for the AI (<see cref="AiCard"/>, which posts to the base's address and leads back here). The account, the devices, the people and the installation are pages of the base (step 6a of 1.0). Any signed-in person may change their own settings, whatever the role.
/// </summary>
[Page("/settings", Permissions.Session, MaxBody = 4096)]
public sealed class SettingsPage(ReadAiState readAi) : Page
{
    private AiState _ai = new(false, false, 0, 0);

    public override async ValueTask Load(PageContext c)
    {
        var ai = await c.Run(readAi, default);
        if (!ai.Ok) { c.Fail(ai.Error!); return; }
        _ai = ai.Value;
    }

    public override void Define(PageBody page)
    {
        page.Title("settings.title").Layout("narrow stack");
        // a phone has no side menu: the areas (the list, the look, the account, the AI, the installation) are a list first (decision 422); the look of the app is the area "Appearance", the list setting the area "List"
        page.Add(new SettingsAreas());
        page.Add(new AiCard(Form, _ai, "/settings"));
    }
}
