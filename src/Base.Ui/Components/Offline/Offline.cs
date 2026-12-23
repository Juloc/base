using System.Globalization;
using Base.Service;

namespace Base.Ui;

/// <summary>
/// What a page of an offline set shows (decision 908): the set, its address and the rows the app's read service answered. The same object without rows is the shell the worker answers with when there is no network.
/// Made by the base (<c>OfflineSets.LoadAsync</c>); <see cref="Component"/> is the markup the set declares.
/// </summary>
public sealed class OfflineView
{
    private readonly Func<OfflineView, IComponent> _make;

    public OfflineView(string set, string page, IReadOnlyList<OfflineRow> rows, Func<OfflineView, IComponent>? make = null, bool shell = false)
    {
        Set = set;
        Page = page;
        Rows = rows;
        IsShell = shell;
        _make = make ?? (static v => new OfflineList(v));
    }

    public string Set { get; }

    /// <summary>The address of the page: where a form of the list posts without script.</summary>
    public string Page { get; }

    public IReadOnlyList<OfflineRow> Rows { get; }

    /// <summary>The markup is written for the shell: no rows and no token, the script fills it from the copy on the device.</summary>
    public bool IsShell { get; }

    /// <summary>The markup the set declares, for this view.</summary>
    public IComponent Component() => _make(this);
}

/// <summary>
/// The ready list of an offline set: rows with a round tick, one field to add a line, and one quiet line that says "no network, 3 wait" and what was not taken over. Online it is written by the server with the rows and works without script
/// (each tick is a small form, the field a form that posts to the page); with script the actions go into the queue on the device. In the shell without a network the script writes the same rows from the copy.
/// <para>
/// The names of the actions are those the set declares. The tick action's input is <c>{"done": true|false}</c>, the add action's <c>{"text": "..."}</c>. An app that shows its rows its own way writes its own component and script and uses
/// <c>readCopy</c> and <c>queue</c> of <c>c/offline-core.js</c>.
/// </para>
/// </summary>
public sealed class OfflineList(OfflineView view) : IComponent
{
    private const string TickKey = "offline.tick", UntickKey = "offline.untick";

    /// <summary>The name of the tick action, null for a list without ticks.</summary>
    public string? Tick { get; init; } = "tick";

    /// <summary>The name of the add action, null for a list without the field.</summary>
    public string? Add { get; init; } = "add";

    /// <summary>The label of the field (a text key).</summary>
    public string AddLabelKey { get; init; } = "offline.add_label";

    /// <summary>The longest text of the field.</summary>
    public int AddLength { get; init; } = 200;

    /// <summary>The words of an empty list (a text key).</summary>
    public string EmptyKey { get; init; } = "offline.none";

    private static readonly Attr DataSet = Attr.Data("set"), DataTick = Attr.Data("tick"), DataAdd = Attr.Data("add"), DataShell = Attr.Data("shell"), DataRow = Attr.Data("row"), DataVersion = Attr.Data("version"), DataMark = Attr.Data("mark"),
        DataRows = Attr.Data("rows"), DataNotes = Attr.Data("notes"), DataTemplate = Attr.Data("tpl"), DataTitle = Attr.Data("title"), DataDismiss = Attr.Data("dismiss"),
        WordOff = Attr.Data("w-off"), WordWaiting = Attr.Data("w-waiting"), WordSignIn = Attr.Data("w-signin"), WordDropped = Attr.Data("w-dropped"), WordOld = Attr.Data("w-old"), WordFull = Attr.Data("w-full"), WordTick = Attr.Data("w-tick"), WordUntick = Attr.Data("w-untick"), WordNothing = Attr.Data("w-nothing");

    public void Write(ref Html h)
    {
        h.Use("c/OfflineList.js");
        h.Open(Tag.BOfflineList); h.Class("offline-list"u8); h.Class("stack"u8);
        h.Set(DataSet, view.Set);
        if (Tick is not null) h.Set(DataTick, Tick);
        if (Add is not null) h.Set(DataAdd, Add);
        if (view.IsShell) h.Flag(DataShell);
        // the words the script says (I18N-01: a script writes no words of its own)
        h.AttrT(WordOff, "offline.off");
        h.AttrT(WordWaiting, "offline.waiting");
        h.AttrT(WordSignIn, "offline.signin");
        h.AttrT(WordDropped, "offline.dropped");
        h.AttrT(WordOld, "offline.why.old");
        h.AttrT(WordFull, "offline.why.full");
        h.AttrT(WordTick, "offline.tick");
        h.AttrT(WordUntick, "offline.untick");
        h.AttrT(WordNothing, "offline.nothing");

        h.Open(Tag.P); h.Class("offline-line"u8); h.Set(Attr.Role, "status"); h.Flag(Attr.Hidden); h.Close(Tag.P);
        h.Open(Tag.A); h.Class("offline-signin"u8); h.Set(Attr.Href, "/sign-in"); h.Flag(Attr.Hidden); h.T("offline.signin_go"); h.Close(Tag.A);
        h.Open(Tag.Ul); h.Class("offline-notes"u8); h.Set(DataNotes, ""); h.Flag(Attr.Hidden); h.Close(Tag.Ul);

        var now = h.Context.Now;
        var rows = view.Rows.Where(r => r.DueFrom is null || r.DueFrom <= now).ToList();
        h.Open(Tag.Div); h.Class("card"u8);
        h.Open(Tag.Ul); h.Class("list"u8); h.Set(DataRows, "");
        WriteRows(ref h, rows);
        h.Close(Tag.Ul);
        h.Open(Tag.P); h.Class("muted"u8); h.Class("offline-empty"u8); if (rows.Count > 0 || view.IsShell) h.Flag(Attr.Hidden); h.T(EmptyKey); h.Close(Tag.P);
        h.Close(Tag.Div);

        // one empty row, one empty heading and one empty note: the script copies them, so what it writes is the markup of the server
        h.Open(Tag.Template); h.Set(DataTemplate, "row"); WriteRow(ref h, new OfflineRow("", "")); h.Close(Tag.Template);
        h.Open(Tag.Template); h.Set(DataTemplate, "group"); WriteGroupOpen(ref h, ""); h.Close(Tag.Ul); h.Close(Tag.Li); h.Close(Tag.Template);
        h.Open(Tag.Template); h.Set(DataTemplate, "note");
        h.Open(Tag.Li); h.Open(Tag.Span); h.Close(Tag.Span);
        h.Open(Tag.Button); h.Class("btn"u8); h.Class("ghost"u8); h.Set(Attr.Type, "button"); h.Set(DataDismiss, ""); h.T("offline.dismiss"); h.Close(Tag.Button);
        h.Close(Tag.Li);
        h.Close(Tag.Template);

        if (Add is not null)
        {
            Form.Begin(ref h, view.Page, "offline-add");
            Hidden(ref h, "act", Add);
            h.Open(Tag.Input); h.Class("input"u8); h.Set(Attr.Type, "text"); h.Set(Attr.NameOf, "text"); h.Set(Attr.Maxlength, AddLength.ToString(CultureInfo.InvariantCulture)); h.Flag(Attr.Required);
            h.Set(Attr.Autocomplete, "off"); h.AttrT(Attr.AriaLabel, AddLabelKey); h.AttrT(Attr.Placeholder, AddLabelKey);
            h.Open(Tag.Button); h.Class("btn"u8); h.Class("go"u8); h.Set(Attr.Type, "submit"); h.T("offline.add"); h.Close(Tag.Button);
            h.Close(Tag.Form);
        }
        h.Close(Tag.BOfflineList);
    }

    private void WriteRows(ref Html h, List<OfflineRow> rows)
    {
        if (!rows.Any(r => r.Group is not null)) { foreach (var row in rows) WriteRow(ref h, row); return; }
        foreach (var group in rows.GroupBy(r => r.Group ?? ""))
        {
            WriteGroupOpen(ref h, group.Key);
            foreach (var row in group) WriteRow(ref h, row);
            h.Close(Tag.Ul);
            h.Close(Tag.Li);
        }
    }

    private static void WriteGroupOpen(ref Html h, string title)
    {
        h.Open(Tag.Li); h.Class("grp"u8);
        h.Open(Tag.H3); h.Class("grp-title"u8); h.Text(title); h.Close(Tag.H3);
        h.Open(Tag.Ul); h.Class("grp-rows"u8);
    }

    private void WriteRow(ref Html h, OfflineRow row)
    {
        h.Open(Tag.Li);
        h.Set(DataRow, row.Id); h.Set(DataVersion, row.Version);
        if (row.Mark is not null) h.Set(DataMark, row.Mark);
        h.Open(Tag.Div); h.Class("row"u8); h.Class("wrap"u8); if (row.Done) h.Class("ticked"u8);          // not "done": the kit hides a div of that class
        if (Tick is not null)
            TickButton.Write(ref h, view.Page, row.Done, row.Done ? UntickKey : TickKey,
                labelValues: [("title", row.Text)],
                fields: [("act", Tick), ("row", row.Id), ("version", row.Version), ("mark", row.Mark ?? "")]);
        h.Open(Tag.Div); h.Class("g"u8);
        h.Open(Tag.Span); h.Class("rn"u8); h.Set(DataTitle, ""); h.Text(row.Text); h.Close(Tag.Span);
        h.Open(Tag.Span); h.Class("rm"u8); if (string.IsNullOrEmpty(row.Sub)) h.Flag(Attr.Hidden); h.Text(row.Sub ?? ""); h.Close(Tag.Span);
        h.Close(Tag.Div);
        h.Close(Tag.Div);
        h.Close(Tag.Li);
    }

    private static void Hidden(ref Html h, string name, string value)
    {
        h.Open(Tag.Input); h.Set(Attr.Type, "hidden"); h.Set(Attr.NameOf, name); h.Set(Attr.Value, value);
    }
}

/// <summary>Registered when the app declares offline sets: the frame of every page then carries <see cref="OfflineMount"/>. No set, no change.</summary>
public sealed record OfflineInfo(IReadOnlyList<string> Sets);

/// <summary>
/// The one element of the frame of an app with offline sets (decision 908). Its script sends what waits, deletes what belongs to somebody else or has lost its access, and asks before a sign-out while something waits. It shows nothing until then.
/// </summary>
internal sealed class OfflineMount(string? person, IReadOnlyList<string> sets) : IComponent
{
    private static readonly Attr DataSets = Attr.Data("sets"), DataPerson = Attr.Data("person"), DataText = Attr.Data("text"), DataWord = Attr.Data("w"), DataStay = Attr.Data("stay"), DataGo = Attr.Data("go");

    public void Write(ref Html h)
    {
        h.Use("c/Offline.js");
        h.Open(Tag.BOffline);
        h.Set(DataSets, string.Join(",", sets));
        if (person is not null) h.Set(DataPerson, person);
        // the question before a sign-out is the base's own small dialog (the one "Discard changes?" uses): a sheet from below on a phone, centred on a wide screen, over the dimmed page
        h.Open(Tag.Dialog); h.Class("sheet"u8); h.Class("size-s"u8); h.Class("blocking"u8); h.Set(Attr.AriaLabelledBy, "offline-ask-title");
        h.Open(Tag.Div); h.Class("sheet-head"u8); h.Open(Tag.H2); h.Class("sheet-title"u8); h.Set(Attr.Id, "offline-ask-title"); h.T("offline.leave.title"); h.Close(Tag.H2); h.Close(Tag.Div);
        h.Open(Tag.Div); h.Class("sheet-body"u8); h.Open(Tag.P); h.Set(DataText, ""); h.AttrT(DataWord, "offline.leave.text"); h.Close(Tag.P); h.Close(Tag.Div);
        h.Open(Tag.Div); h.Class("sheet-foot"u8); h.Open(Tag.Div); h.Class("sheet-foot-end"u8);
        Key(ref h, ButtonKind.Neutral, "offline.leave.stay", Ic.X, DataStay);
        Key(ref h, ButtonKind.Confirm, "offline.leave.go", Ic.Logout, DataGo);
        h.Close(Tag.Div); h.Close(Tag.Div);
        h.Close(Tag.Dialog);
        h.Close(Tag.BOffline);
    }

    private static void Key(ref Html h, ButtonKind kind, string textKey, string icon, Attr what)
    {
        h.Open(Tag.Button); ButtonLook.Classes(ref h, kind, false, false); h.Set(Attr.Type, "button"); h.Set(what, "");
        ButtonLook.Content(ref h, textKey, icon, false);
        ButtonLook.Inside(ref h, textKey, icon, false);
        h.Close(Tag.Button);
    }
}
