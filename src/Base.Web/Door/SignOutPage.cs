using Base.Accounts;
using Base.Service;
using Base.Ui;

namespace Base.Web.Door;

/// <summary>
/// Ends the session: only a post (a link must never sign anybody out), only with the session and its form token (SEC-04). The row is deleted on the server, the cookie is cleared and
/// the person is led to the sign-in. It has no page of its own, so a get answers 405.
/// </summary>
[Page("/sign-out", Permissions.Session, PostOnly = true, MaxBody = DoorPage.MaxBody)]
internal sealed class SignOutPage(SignOut signOut) : Page
{
    public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

    public override void Define(PageBody page) { }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var result = await c.Run(signOut, default);
        return result.Ok ? PageResult.SignedOut("/sign-in") : PageResult.Fail(result.Error!);
    }
}
