using Base.Ui;
using Base.Web;

namespace StartApp.Items;

/// <summary>
/// The offline list of the start app (decision 908, flag <c>--offline-demo</c>; without the flag the set is not declared and the page is a 404). Online the rows are written by the server and each form posts here; the app writes nothing else,
/// the base keeps the copy, the queue and the shell.
/// </summary>
// Budget: a post reads the rows, runs the action through its service and notes its number (the base's own connections).
[Budget(Calls = 3, Trips = 8)]
[Page("/quick-list", "items.read", MaxBody = 4096)]
public sealed class QuickListPage(OfflineSets offline) : Page
{
    public const string Set = "quick";

    private OfflineView? _list;

    public override async ValueTask Load(PageContext c) => _list = await offline.LoadAsync(c, Set);

    public override ValueTask<PageResult> Post(PageContext c, FormData form) => offline.PostAsync(c, form, Set);

    public override void Define(PageBody page)
    {
        page.Title("quick.title").Layout("narrow stack");
        if (_list is not null) page.Add(_list.Component());
    }
}
