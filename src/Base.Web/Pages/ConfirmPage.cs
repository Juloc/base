using Base.Accounts;
using Base.Core;
using Base.Service;
using Base.Ui;

namespace Base.Web.Pages;

/// <summary>
/// "Confirm it is you" (AUTH-15), the page a step with a step-up leads to (the pipeline sends the person here with <c>purpose</c> and <c>next</c>): the current password, or for a person of the hub with an authenticator here a code, proves it;
/// the proof then stands for this session for five minutes and the person goes back to where they came from. <c>next</c> is only ever a path of this server; anything else is dropped and the person goes to the start. A wrong proof counts
/// like a wrong sign-in (AUTH-05) and stands at its field. While a proof of the last five minutes stands, the page leads on at once. A person of the hub without an authenticator here confirms with a fresh sign-in at the hub: that way is the
/// hub step of 1.0 and not here yet, so the page says so and only offers the way back.
/// </summary>
[Page(StepUpRule.ConfirmPath, Permissions.Session, MaxBody = 4096)]
internal sealed class ConfirmPage(ReadStepUp read, ConfirmIdentity confirm) : Page
{
    private string _way = StepUpWays.Password;
    private string _next = "/", _purpose = "";

    private static string NextOf(string? value) => RequestChecks.LocalOrNull(value) ?? "/";

    public override async ValueTask Load(PageContext c)
    {
        _next = NextOf(c.Query("next"));
        _purpose = c.Query("purpose") ?? "";
        var state = await c.Run(read, default);
        if (!state.Ok) { c.Fail(state.Error!); return; }
        if (state.Value.Fresh) { c.Redirect(_next); return; }
        _way = state.Value.Way;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var result = await c.Run(confirm, new ConfirmInput(form.Get("proof"), form.Get("purpose")));
        return result.Ok ? PageResult.Redirect(NextOf(form.Get("next")), "stepup.done") : PageResult.Again(result.Error!);
    }

    public override void Define(PageBody page)
    {
        const string id = "confirm-form";
        var next = NextOf(Form.Value("next", _next));
        page.Title("stepup.title");
        if (_way == StepUpWays.Hub)
        {
            page.AddDialog(new DialogCard("stepup.title", next, [new Muted("stepup.hub")], [], [new LinkButton(next, "common.back", ButtonKind.Quiet)], size: 's'));
            return;
        }
        var totp = _way == StepUpWays.Totp;
        var field = totp
            ? new FormControl("proof", "stepup.code", Form).InputClass("code").Hints("one-time-code", "numeric").Raw().Required().NoEcho().Autofocus()
            : new FormControl("proof", "account.current", Form, ControlKind.Password).Hints("current-password").Required().NoEcho().Autofocus();
        page.AddDialog(new DialogCard("stepup.title", next,
            [
                new ProblemNotice(Form.Problem),
                new Form("/confirm",
                    new Muted(totp ? "stepup.totp" : "stepup.password"),
                    field,
                    new HiddenField("next", next), new HiddenField("purpose", Form.Value("purpose", _purpose))) { Id = id },
            ],
            [], [new LinkButton(next, "common.cancel", ButtonKind.Quiet), new Button("stepup.confirm") { FormId = id, IconName = Ic.Shield }], size: 's'));
    }
}
