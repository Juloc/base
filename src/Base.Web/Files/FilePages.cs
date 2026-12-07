using Base.Accounts;
using Base.Core;
using Base.Service;
using Base.Ui;
using Base.Web.Pages;

namespace Base.Web.Files;

/// <summary>The entries the components show, made from what <c>ListFiles</c> gave; the one place a stored file becomes a list row.</summary>
public static class FileEntries
{
    public static IReadOnlyList<AttachmentEntry> Of(IEnumerable<StoredFile> files) =>
        [.. files.Select(f => new AttachmentEntry(f.Id, f.Name, f.Size, f.MediaType, f.CreatedAt, f.Links))];
}

/// <summary>The use of the space as a bar with its words (used of the whole, in MB); amber from 80 percent, red when it is full.</summary>
internal sealed class FileMeter(FileUse use) : IComponent
{
    public void Write(ref Html h)
    {
        var usedMb = use.Used / 1048576.0;
        var quotaMb = use.Quota / 1048576.0;
        new Meter(usedMb, quotaMb) { LabelKey = "files.space", TextKey = "files.used_of", Tone = use.Used >= use.Quota ? "danger" : use.Used * 5 >= use.Quota * 4 ? "warn" : "" }.Write(ref h);
    }
}

/// <summary>
/// The page of the person's files (decision 407): the space used, the upload field and every file with its menu (open, download, share by link, delete). The files that an app attached to its own rows (their owner key names the row) are in this list too: it is the one
/// place a person sees all they keep. The upload goes to <c>POST /files/upload</c> and comes back here. Any signed-in person; only their own files (the service names the owner, DATA-03).
/// </summary>
[Page(FilePaths.List, Permissions.Session)]
internal sealed class FilesPage(ListFiles list, BaseAppOptions options) : Page
{
    private FileList _files = new([], new FileUse(0, 0, 0));

    public override async ValueTask Load(PageContext c)
    {
        var result = await c.Run(list, new FileQuery());
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _files = result.Value;
    }

    public override void Define(PageBody page)
    {
        page.Title("files.title").Sub("files.intro").Layout("narrow stack");
        page.Add(new Card("files.space", new FileMeter(_files.Use), new Muted("files.limits_hint")));
        page.Add(new Card("files.mine", new Attachments("", FileEntries.Of(_files.Files), FilePaths.List) { CanShare = options.Files?.Share == true }));
    }
}

/// <summary>
/// The page that shares one file by link (FILE-04): the file, its links (live ones with the way to take them back, the others with their state), and the form that makes a new one: for how many days (1 to 90, 7 at first) and, if wanted, how many downloads at most.
/// Making a link asks the person to confirm it is them first (AUTH-15), and the answer to the post shows the address ONCE: it is never stored and never in a redirect, so a reload asks to send the form again, which makes another link. Only the owner's own files:
/// another person's id is a 404.
/// </summary>
[Page("/files/{id:guid}/share", Permissions.Session, MaxBody = 4096, KeepOnStepUp = ["days", "max"])]
internal sealed class FileSharePage(ReadFileWithLinks read, CreateFileLink create, TimeProvider clock) : Page
{
    private FileWithLinks? _file;
    private NewFileLink? _made;
    private string _origin = "", _back = FilePaths.List;
    private Guid _id;

    private static string ReturnOf(PageContext c) => RequestChecksLocal(c.Query("return")) ?? FilePaths.List;

    private static string? RequestChecksLocal(string? path) => Base.Service.RequestChecks.LocalOrNull(path) is { Length: <= 300 } ok ? ok : null;

    public override async ValueTask Load(PageContext c)
    {
        _id = c.RouteGuid("id") ?? Guid.Empty;
        _back = ReturnOf(c);
        var result = await c.Run(read, _id);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _file = result.Value;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        _id = c.RouteGuid("id") ?? Guid.Empty;
        _back = ReturnOf(c);
        var days = int.TryParse(form.Get("days"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
        int? max = null;
        if (form.Get("max").Trim() is { Length: > 0 } m) max = int.TryParse(m, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;
        var result = await c.Run(create, new FileLinkInput(_id, days, max));
        if (!result.Ok) return PageResult.Again(result.Error!);
        _made = result.Value;
        _origin = c.Origin;
        return PageResult.Render();
    }

    private sealed class LinkRow(FileLinkRow link, DateTimeOffset now, string back) : IComponent
    {
        private sealed class Sub(FileLinkRow link) : IComponent
        {
            public void Write(ref Html h)
            {
                h.T("files.link_expires", ("date", h.When(link.ExpiresAt)));
                h.Text(" · ");
                if (link.MaxDownloads is { } max) h.T("files.link_downloads_of", ("n", link.Downloads), ("max", max)); else h.T("files.link_downloads", ("n", link.Downloads));
            }
        }

        private string EndedText()
        {
            if (link.RevokedAt is not null) return "files.state.revoked";
            return link.ExpiresAt <= now ? "files.state.expired" : "files.state.used";
        }

        public void Write(ref Html h)
        {
            IComponent end;
            if (link.Live(now)) end = new LinkButton(FilePaths.RevokeLink(link.Id) + "?return=" + Uri.EscapeDataString(back), "files.revoke", ButtonKind.QuietDanger);
            else end = new Badge(EndedText(), "gone");
            new ListRow(new Lead(Ic.Globe, link.Live(now) ? null : "f"), new Inline<DateTimeOffset>(static (ref Html w, DateTimeOffset at) => w.T("files.link_title", ("date", w.When(at))), link.CreatedAt), new Sub(link), end).Write(ref h);
        }
    }

    public override void Define(PageBody page)
    {
        page.Title("files.share_title").Back(_back).Layout("narrow stack");
        if (_made is { } made)
        {
            var url = _origin + FilePaths.Public(made.Token);
            page.AddDialog(new DialogCard("files.link_made", FilePaths.Share(_id, _back),
                [
                    new Notice("warn", new T("files.link_once")),
                    new El(Tag.Div, new CopyText(url, "files.copy")).Class("line"),
                    new Muted(new Inline<DateTimeOffset>(static (ref Html h, DateTimeOffset at) => h.T("files.link_expires", ("date", h.When(at))), made.ExpiresAt)),
                ],
                [], [new LinkButton(FilePaths.Share(_id, _back), "files.done", ButtonKind.Primary) { IconName = Ic.Check }]));
            return;
        }
        var file = _file!.File;
        page.Add(new Card("files.share_file", new ListRow(new Lead("file"), new Text(file.Name), new FileFacts(file))));
        var now = clock.GetUtcNow();
        var form = new Form(FilePaths.Share(_id, _back),
            new FormControl("days", "files.days", Form, ControlKind.Number, 3, FileRules.DefaultLinkDays.ToString(System.Globalization.CultureInfo.InvariantCulture)).Range("1", FileRules.MaxLinkDays.ToString(System.Globalization.CultureInfo.InvariantCulture)).Hint("files.days_hint").Required(),
            new FormControl("max", "files.max", Form, ControlKind.Number, 5).Range("1", FileRules.MaxLinkDownloads.ToString(System.Globalization.CultureInfo.InvariantCulture)).Hint("files.max_hint"),
            new El(Tag.Div, new Button("files.link_make") { IconName = Ic.Globe }).Class("form-actions"));
        page.Add(new Card("files.link_new", new ProblemNotice(Form.Problem), new Muted("files.link_warning"), form));
        page.Add(new Card("files.links", _file.Links.Count == 0 ? new Muted("files.links_none") : new RowList([.. _file.Links.Select(l => (IComponent)new LinkRow(l, now, _back))])));
    }
}

/// <summary>The size and the day of a file, as the second line of its row.</summary>
internal sealed class FileFacts(StoredFile file) : IComponent
{
    public void Write(ref Html h)
    {
        h.Bytes(file.Size);
        h.Text(" · ");
        h.Moment(file.CreatedAt);
    }
}

/// <summary>The question before a file is deleted (DIALOG-01): it is named, the button says what it does. Its links stop at once; the bytes go after a day. Only the owner's files: another person's id is a 404, as for one that is not there (DATA-03).</summary>
[Page("/files/{id:guid}/delete", Permissions.Session, MaxBody = 4096)]
internal sealed class FileDeletePage(ReadFileWithLinks read, DeleteFile delete) : Page
{
    private FileWithLinks? _file;
    private string _back = FilePaths.List;

    private static string ReturnOf(PageContext c) => Base.Service.RequestChecks.LocalOrNull(c.Query("return")) is { Length: <= 300 } ok ? ok : FilePaths.List;

    public override async ValueTask Load(PageContext c)
    {
        _back = ReturnOf(c);
        var result = await c.Run(read, c.RouteGuid("id") ?? Guid.Empty);
        if (!result.Ok) { c.Fail(result.Error!); return; }
        _file = result.Value;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var result = await c.Run(delete, c.RouteGuid("id") ?? Guid.Empty);
        return result.Ok ? PageResult.Redirect(ReturnOf(c), "files.deleted") : PageResult.Fail(result.Error!);
    }

    public override void Define(PageBody page)
    {
        var file = _file!.File;
        page.Title("files.delete_title").AddDialog(new ConfirmDialog("files.delete_title",
            [new Muted(new El(Tag.Strong, new Text(file.Name))), new Muted(_file.Links.Any(l => l.RevokedAt is null) ? "files.delete_text_links" : "files.delete_text")], "files.delete", FilePaths.Delete(file.Id, _back), _back));
    }
}

/// <summary>The question before a link is taken back: it stops opening at once. Only the owner's links: another person's id is a 404.</summary>
[Page("/files/links/{id:guid}/revoke", Permissions.Session, MaxBody = 4096)]
internal sealed class FileLinkRevokePage(RevokeFileLink revoke) : Page
{
    private Guid _id;
    private string _back = FilePaths.List;

    private static string ReturnOf(PageContext c) => Base.Service.RequestChecks.LocalOrNull(c.Query("return")) is { Length: <= 300 } ok ? ok : FilePaths.List;

    public override ValueTask Load(PageContext c)
    {
        _id = c.RouteGuid("id") ?? Guid.Empty;
        _back = ReturnOf(c);
        return ValueTask.CompletedTask;
    }

    public override async ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        var result = await c.Run(revoke, c.RouteGuid("id") ?? Guid.Empty);
        // back to the page that shares the file, which is where the link was seen
        return result.Ok ? PageResult.Redirect(FilePaths.Share(result.Value, ReturnOf(c) == FilePaths.List ? null : ReturnOf(c)), "files.revoked") : PageResult.Fail(result.Error!);
    }

    public override void Define(PageBody page) =>
        page.Title("files.revoke_title").AddDialog(new ConfirmDialog("files.revoke_title", [new Muted("files.revoke_text")], "files.revoke", FilePaths.RevokeLink(_id) + "?return=" + Uri.EscapeDataString(_back), _back));
}

/// <summary>The card of the account page (decision 407): the space used and the way to the page of the files. Drawn only for an app that sets <c>BaseAppOptions.Files</c>.</summary>
internal sealed class FilesCard(FileUse use) : IComponent
{
    public void Write(ref Html h) =>
        new Card("files.account", new FileMeter(use), new El(Tag.Div, new LinkButton(FilePaths.List, "files.open_page", ButtonKind.Outline)).Class("form-actions")).Write(ref h);
}
