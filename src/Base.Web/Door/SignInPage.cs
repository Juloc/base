using Base.Accounts;
using Base.Service;
using Base.Ui;

namespace Base.Web.Door;

/// <summary>
/// The sign-in: name, password and code in one form (AUTH-01). A failure shows the same words whatever was wrong (AUTH-08), keeps the name and empties password and code;
/// a lockout says how long to wait. A recovery code goes in the same field: <c>?recovery=1</c> shows the page with a plain text field instead of the number keyboard (a link, no script).
/// Success sets the session cookie (the pipeline does it) and leads to <c>next</c> when that is a path of this server, else to the start. A signed-in person goes to the start; while
/// no account exists the page leads to the setup.
/// </summary>
[Page("/sign-in", PageAttribute.Public, MaxBody = DoorPage.MaxBody)]
internal sealed class SignInPage(ReadSetupState setupState, SignIn signIn, DoorBrand brand) : Page
{
    private bool _recovery;
    private string? _next;

    public override async ValueTask Load(PageContext c)
    {
        if (c.Caller is not null) { c.Redirect("/"); return; }
        var open = await c.Run(setupState, default);
        if (!open.Ok) { c.Fail(open.Error!); return; }
        if (open.Value) { c.Redirect("/setup"); return; }
        _recovery = c.Query("recovery") == "1";
        _next = RequestChecks.LocalOrNull(c.Query("next"));
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var result = await c.Run(signIn, new SignInInput(form.Get("user"), form.Get("password"), form.Get("code")));
        if (!result.Ok) return PageResult.Again(result.Error!);
        var signedIn = result.Value;
        return PageResult.SignedIn(RequestChecks.LocalOrNull(form.Get("next")) ?? "/", signedIn.Token, signedIn.RecoveryLeft <= 3 ? "auth.recovery_few" : null);
    }

    public override void Define(PageBody page)
    {
        // what was entered (a failed post) wins over what the address said: the mode and the next stop travel in hidden fields
        var recovery = Form.Value("recovery", _recovery ? "1" : "") == "1";
        var next = RequestChecks.LocalOrNull(Form.Value("next", _next ?? ""));
        var other = "/sign-in?" + string.Join('&', new[] { recovery ? null : "recovery=1", next is null ? null : "next=" + Uri.EscapeDataString(next) }.Where(p => p is not null));
        var code = recovery
            ? new FormControl("code", "auth.recovery_code", Form, maxLength: 40).LabelHidden("auth.recovery_placeholder").InputClass("code").Hints("one-time-code").Raw().Required().NoEcho()
            : new FormControl("code", "auth.code", Form, maxLength: 40).LabelHidden("auth.code_placeholder").InputClass("code").Hints("one-time-code", "numeric").Raw().Required().NoEcho();

        var fields = new List<IComponent>
        {
            new FormControl("user", "auth.user", Form, maxLength: 100).LabelHidden().Hints("username").Raw().Required().Autofocus(),
            new FormControl("password", "auth.password", Form, ControlKind.Password).LabelHidden().Hints("current-password").Required().NoEcho(),
            code,
            new El(Tag.Div, new QuietLink(other.TrimEnd('?'), recovery ? "auth.use_app" : "auth.use_recovery")).Class("auth-aside"),
        };
        if (next is not null) fields.Add(new HiddenField("next", next));
        if (recovery) fields.Add(new HiddenField("recovery", "1"));
        fields.Add(new Button("auth.sign_in") { Wide = true });

        page.Door().Title("auth.title")
            .Add(new DoorCard(brand, "auth.title", new LocalizedText(brand.Line), Form.Problem, 0, 0, new Form("/sign-in", [.. fields]) { Layout = "auth-form" }));
    }
}

/// <summary>Constants of the door's pages.</summary>
internal static class DoorPage
{
    /// <summary>The body of a post to a door page at most: a form of three short fields (as the 0.x door, <c>MaxAuthBody</c>).</summary>
    public const int MaxBody = 4096;
}
