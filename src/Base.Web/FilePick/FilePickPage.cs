using Base.Service;
using Base.Ui;

namespace Base.Web;

/// <summary>
/// The dialog "Choose a file" (decision 876), a page of its own that the script of <c>FilePick.Field</c> fetches as a card and shows over the page the field is on; opened at its own address it is the same card as a page. Any signed-in person.
/// The query names the field it belongs to (<c>field=pick-{name}</c>), whether it takes several files (<c>multiple=1</c>) and the accept list (<c>accept=</c>), each checked here before it is written back into the card. It holds no data of the person.
/// </summary>
[Page(FilePick.DialogPath, Permissions.Session)]
internal sealed class FilePickPage(IFilePickView view) : Page
{
    private string _field = "pick-file";
    private bool _multiple;
    private string _accept = "";

    public override ValueTask Load(PageContext c)
    {
        var field = c.Query("field") ?? "";
        if (field.StartsWith("pick-", StringComparison.Ordinal) && FilePick.NameOk(field[5..])) _field = field;
        _multiple = c.Query("multiple") == "1";
        if (c.Query("accept") is { } accept && FilePick.AcceptOk(accept)) _accept = accept;
        return ValueTask.CompletedTask;
    }

    /// <summary>The pick page of the Files app for this app: its id, whether several files may be chosen and the accept list (the contract's <c>GET {files}/pick?app=&amp;multiple=&amp;accept=</c>).</summary>
    private string? FilesUrl() => view.PickOrigin is { } origin
        ? origin + "/pick?app=" + Uri.EscapeDataString(view.AppId) + "&multiple=" + (_multiple ? "1" : "0") + (_accept.Length > 0 ? "&accept=" + Uri.EscapeDataString(_accept) : "")
        : null;

    public override void Define(PageBody page) => page.Title("pick.title").AddDialog(FilePickDialog.Card(_field, _multiple, _accept, "/", FilesUrl(), view.PickOrigin, view.Drive));
}
