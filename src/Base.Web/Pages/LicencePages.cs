using Base.Service;
using Base.Ui;

namespace Base.Web.Pages;

/// <summary>
/// The browser libraries of someone else that this installation ships (decision 703): one card per library with its name, its version and its licence in a closed fold. Every signed-in person may read it (a licence is no secret);
/// the files were checked at start (decision 702), so a library here always has both. The licence text is encoded (SEC-04), in a <c>pre</c>.
/// </summary>
[Page("/settings/licences", Permissions.Session)]
internal sealed class LicencesPage(Assets assets) : Page
{
    private sealed class Licence(string text) : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Pre); h.Class("pre"u8); h.Set(Attr.Tabindex, "0"); h.Text(text); h.Close(Tag.Pre);
        }
    }

    public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

    public override void Define(PageBody page)
    {
        page.Title("licences.title").Layout("narrow stack").Back("/settings");
        if (assets.Libraries.Count == 0) { page.Add(new EmptyState(Ic.Book, "licences.none")); return; }
        foreach (var lib in assets.Libraries)
            page.Add(new Card(null,
                new El(Tag.Strong, new Text(lib.Name)),
                new Muted(new Say("licences.version", ("version", lib.Version))),
                new FoldCard("licences.text", new Licence(lib.Licence))));
    }
}
