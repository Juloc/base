using Base.Accounts;
using Base.Service;
using Base.Ui;
using Base.Web.Files;

namespace Base.Web;

/// <summary>
/// The dialog "Save in Files" (decision 888), a page of its own that the script of the menu line fetches as a card: the Files app's save page in a frame, made from what the line carried (the app's id of the file, its name and its size, checked here) and from
/// what this app is (<c>from</c> is the app's own name, never a query value). Any signed-in person; without a connection with the right <c>files.save</c> it is a 404, as the menu line is not there either. It holds no data of the person. A person who is not connected with the hub gets one sentence and no frame.
/// </summary>
[Page(FilePick.SaveDialogPath, Permissions.Session)]
internal sealed class FileSavePage(IFilePickView view, AppInfo info, HubPeople people) : Page
{
    private string _ref = "", _name = "file", _token = "";
    private long _size;
    private bool _ok, _linked;

    public override async ValueTask Load(PageContext c)
    {
        _ref = c.Query("ref") ?? "";
        _name = FileNames.Clean(c.Query("name"));
        _size = long.TryParse(c.Query("size"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n <= 1L << 40 ? n : 0;
        _token = c.Caller?.FormToken ?? "";
        _ok = view.SaveOrigin is not null && _ref.Length is > 0 and <= 200 && !_ref.Any(char.IsControl);
        if (!_ok) c.Fail(Base.Core.Error.NotFound());
        else _linked = c.Caller is { } caller && await people.SubOfAsync(caller.UserId, c.Ct) is not null;
    }

    /// <summary>The save page of the Files app for this file (the contract's <c>GET {files}/save?app=&amp;name=&amp;size=&amp;from=</c>).</summary>
    private string FilesUrl() => view.SaveOrigin + "/save?app=" + Uri.EscapeDataString(view.AppId) + "&name=" + Uri.EscapeDataString(_name) + "&size=" + _size.ToString(System.Globalization.CultureInfo.InvariantCulture) + "&from=" + Uri.EscapeDataString(info.Name);

    public override void Define(PageBody page) =>
        page.Title("pick.save_title").AddDialog(_linked ? FileSaveDialog.Card(_ref, FilesUrl(), view.SaveOrigin!, _token, "/") : FileSaveDialog.NotLinked("/"));
}
