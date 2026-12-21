using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>
/// The content of the demo desk's windows (decision 850): what a Files window and a To-Do window look like when they are made of the kit's own parts: the side list (<c>nav</c>, <c>nav-item</c>), a toolbar with a search field and
/// buttons, tabs, and list rows with a lead. Made-up data only; the English words stand here because the catalogue is English only. A real app draws its own window content; this is only for a look at the desk.
/// </summary>
internal static class DeskDemoWindows
{
    private static El Side(string current, params (string Icon, string Text)[] places)
    {
        var nav = new El(Tag.Nav).Class("nav").Set(Attr.AriaLabel, "Places");
        foreach (var (icon, text) in places)
        {
            var a = new El(Tag.A, new Icon(icon), new El(Tag.Span, new Text(text))).Class("nav-item").Set(Attr.Href, "#");
            if (text == current) a.Set(Attr.AriaCurrent, "page");
            nav.Add(a);
        }
        return nav;
    }

    private static El Label(string text) => new El(Tag.Div, new Text(text)).Class("nav-label");

    private static El Find(string placeholder) => new El(Tag.Label, new Icon(Ic.Search), new El(Tag.Input).Set(Attr.Type, "search").Set(Attr.Placeholder, placeholder).Set(Attr.AriaLabel, placeholder)).Class("d-find");

    private static El Button(string text, string icon, bool primary) => new El(Tag.A, new Icon(icon), new El(Tag.Span, new Text(text))).Class(primary ? "btn go" : "btn ghost").Set(Attr.Href, "#");

    private static ListRow Item(string icon, string tone, string name, string when, string size) => new(new Lead(icon, tone), new Text(name), new Text(when), new Text(size));

    /// <summary>A Files window: the places at the left, the toolbar and the rows of a folder.</summary>
    public static IComponent Files() => new El(Tag.Div,
        new El(Tag.Aside, Side("My files", (Ic.Folder, "My files"), (Ic.Clock, "Recent"), (Ic.Star, "Favourites"), (Ic.Inbox, "Downloads")), Label("Folders"), Side("", (Ic.Folder, "Documents"), (Ic.Folder, "Pictures"), (Ic.Folder, "Projects")), Label("Places"), Side("", (Ic.Disk, "Home server"), (Ic.Trash, "Bin"))).Class("d-app-side"),
        new El(Tag.Div,
            new El(Tag.Div, new El(Tag.H2, new Text("My files")), Find("Search")).Class("d-app-head"),
            new El(Tag.Div, Button("Folder", Ic.Plus, true), Button("Name", Ic.Sort, false)).Class("d-app-bar"),
            new RowList(Item(Ic.Folder, "f", "Pictures", "Monday", "6 items"), Item(Ic.Folder, "f", "Documents", "Yesterday", "12 items"), Item(Ic.Music, "f", "Music", "Sunday", "48 items"), Item(Ic.Folder, "f", "Projects", "Today", "3 items"),
                Item(Ic.Video, "f", "Videos", "Friday", "9 items"), Item(Ic.Disk, "c", "Budget.xlsx", "Yesterday", "156 KB"), Item(Ic.Image, "c", "Sunset.jpg", "Monday", "3.8 MB"), Item(Ic.Draft, "d", "Holiday plan.pdf", "Today, 09:14", "2.4 MB")),
            new El(Tag.Div, new Text("8 items")).Class("d-app-foot")).Class("d-app-main")).Class("d-app");

    private static ListRow TaskRow(string title, string sub, bool done) => new(new Lead(Ic.Check, done ? "c" : null), new Text(title), new Text(sub));

    /// <summary>A To-Do window: tabs over the day's list, the open tasks, then the done ones.</summary>
    public static IComponent Todo() => new El(Tag.Div,
        new El(Tag.Div,
            new El(Tag.Nav, Tab("Inbox", false), Tab("Today", true), Tab("Next", false), Tab("All", false)).Class("tabbar").Set(Attr.AriaLabel, "Lists"),
            new El(Tag.Div, new El(Tag.H2, new Text("Today")), new El(Tag.Span, new Text("3 open")).Class("d-app-count")).Class("d-app-head"),
            new RowList(TaskRow("Clean the bathroom", "1 day overdue", false), TaskRow("Finish the holiday plan", "10:00 \u00b7 Private", false), TaskRow("Add to the shopping list", "17:30 \u00b7 Kitchen", false),
                TaskRow("Water the plants", "Every 3 days", true), TaskRow("Pick up the parcel", "Private", true)),
            new El(Tag.Div, Button("Add a task", Ic.Plus, true)).Class("d-app-bar")).Class("d-app-main")).Class("d-app single");

    private static El Tab(string text, bool current)
    {
        var a = new El(Tag.A, new El(Tag.Span, new Text(text))).Class("tabbar-item").Set(Attr.Href, "#");
        if (current) a.Set(Attr.AriaCurrent, "page");
        return a;
    }
}
