using System.Text.Json;
using Base.Accounts;
using Base.Service;
using Base.Ui;

namespace Base.Web;

/// <summary>
/// <c>GET /base/pick/drive?folder={id}&amp;cursor={c}</c> (decision 879), the one door of the Google Drive source (<see cref="RawDoors.FilePickDoors"/>, proof: the session): the script of the dialog asks its own server, the server asks Drive with the person's
/// access token (<c>drive.readonly</c>). The answer is JSON: <c>{ folders: [{id, name}], files: [{id, name, size, type, modified}], next }</c>, or <c>{ connect: "/outside/google-drive/connect" }</c> when the person has no usable connection (never connected, the
/// grant ended, no client set up): the dialog then shows "Connect Google". The own origin (<c>Sec-Fetch-Site</c>) and the header <c>X-Base: 1</c> come first; the folder and the cursor are checked before they go anywhere.
/// </summary>
internal static class FileDriveDoor
{
    public static void MapFileDriveDoor(this IEndpointRouteBuilder app) => app.MapGet(FilePick.DrivePath, ListAsync).ExcludeFromDescription();

    private static IResult Connect() => Results.Json(new { connect = OutsidePaths.Connect(FilePick.DriveProvider) });

    private static async Task<IResult> ListAsync(HttpContext ctx, OutsideTokens tokens, DriveClient drive)
    {
        var request = ctx.Request;
        if (!RequestChecks.FetchSiteOk(request) || request.Headers["X-Base"] != "1") { await HubDoors.Refuse(ctx); return Results.Empty; }
        if (await Files.FileDoors.SessionAsync(ctx) is not { } session) return Results.Empty;
        var caller = session.Caller;
        var folder = request.Query["folder"].Count == 1 && request.Query["folder"][0] is { Length: > 0 } f ? f : "root";
        var cursor = request.Query["cursor"].Count == 1 ? request.Query["cursor"][0] : null;
        if (!DriveClient.IdOk(folder) || (cursor is not null && !DriveClient.CursorOk(cursor))) return Results.Json(new { code = "failed" }, statusCode: StatusCodes.Status400BadRequest);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            string? token;
            try { token = await tokens.AccessTokenAsync(caller.UserId, FilePick.DriveProvider, ctx.RequestAborted); }
            catch (OutsideException) { return Results.Json(new { code = "failed" }, statusCode: StatusCodes.Status502BadGateway); }
            if (token is null) return Connect();
            var (failure, listing) = await drive.ListAsync(token, folder, cursor, ctx.RequestAborted);
            if (failure == DriveFailure.None)
                return Results.Json(new
                {
                    folders = listing!.Folders.Select(x => new { id = x.Id, name = x.Name }),
                    files = listing.Files.Select(x => new { id = x.Id, name = x.Name, size = x.Size, type = x.Type, modified = x.Modified }),
                    next = listing.Next,
                });
            if (failure == DriveFailure.Rejected)
            {
                // the token may only be old: a fresh one once; a second refusal ends the connection and the person connects again
                if (attempt == 0 && await tokens.RejectedAsync(caller.UserId, FilePick.DriveProvider, token, ctx.RequestAborted) == OutsideRejection.Retry) continue;
                return Connect();
            }
            return Results.Json(new { code = failure == DriveFailure.Gone ? "gone" : "failed" }, statusCode: failure == DriveFailure.Gone ? StatusCodes.Status404NotFound : StatusCodes.Status502BadGateway);
        }
        return Connect();
    }
}

/// <summary>
/// Where the person lands after Google (the return path of the outside provider <c>google-drive</c>, decision 879): the connect is finished under their own session (<c>FinishOutsideConnect</c>), and a window that was opened for it closes itself and tells the
/// dialog that is waiting (script); without script it says what happened and leads back. Only an app that sets <c>FilePickOptions.Drive</c> has it.
/// </summary>
[Page(FilePick.DriveDonePath, Permissions.Session)]
internal sealed class FileDriveDonePage(FinishOutsideConnect finish) : Page
{
    private string _state = "failed";

    public override async ValueTask Load(PageContext c)
    {
        var result = c.Query("result");
        if (c.Query("outside") != FilePick.DriveProvider) { _state = "failed"; return; }
        if (result == "ready") _state = (await c.Run(finish, new OutsideProviderInput(FilePick.DriveProvider))).Ok ? "done" : "failed";
        else _state = result is "denied" or "noclient" ? result : "failed";
    }

    public override void Define(PageBody page) => page.Title("pick.drive_title").Layout("narrow stack").Add(new FilePickDone(_state));
}

/// <summary>The page the person lands on after Google (<see cref="FilePick.DriveDonePath"/>): one line of what happened and a way back; with script it tells the dialog that waits and closes the window it was opened in.</summary>
internal sealed class FilePickDone(string state) : IComponent
{
    private static readonly Attr DataState = Attr.Data("state");

    public void Write(ref Html h)
    {
        h.Use("c/FilePick.js");
        h.Open(Tag.BPickDone); h.Set(DataState, state);
        h.Open(Tag.P); h.T(state switch { "done" => "pick.drive_done", "denied" => "pick.drive_denied", "noclient" => "pick.drive_noclient", _ => "pick.drive_failed_connect" }); h.Close(Tag.P);
        h.Close(Tag.BPickDone);
    }
}
