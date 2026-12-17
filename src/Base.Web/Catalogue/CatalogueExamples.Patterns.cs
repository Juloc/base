using Base.Core;
using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>
/// SPIKE: the six page patterns of the plan of the UI layer (step 6) with demo data, a short list of things to remember. Pictures only; not merged.
/// </summary>
internal static partial class CatalogueExamples
{
    private sealed record Memo(string Id, string Title, string Due, string State, string Note, string List, bool Done);

    private static readonly Memo[] Memos =
    [
        new("1", "Water the plants", "Today 18:00", "Open", "The ferns need a lot, the cactus none at all.", "Home", false),
        new("2", "Call the dentist", "Tomorrow", "Open", "Ask for an appointment in the morning.", "Errands", false),
        new("3", "Pay the electricity bill", "2 days late", "Late", "The reference number is on the letter.", "Money", false),
        new("4", "Plan the weekend trip", "Friday", "Open", "Trains leave every hour.", "Free time", false),
        new("5", "Renew the library card", "Yesterday", "Done", "", "Errands", true),
        new("6", "Back up the photos", "Next week", "Open", "Use the big drive.", "Home", false),
    ];

    private static Badge StateBadge(Memo m) => m.State switch { "Done" => Badge.Ok("catalog.pat.state_done"), "Late" => Badge.Danger("catalog.pat.state_late"), _ => Badge.Wait("catalog.pat.state_open") };

    private static readonly FormField<Memo>[] MemoFieldsSmall =
    [
        new("title", "catalog.pat.fld_title", m => m.Title, MaxLength: 80),
        new("due", "catalog.pat.fld_due", m => m.Due),
        new("note", "catalog.pat.fld_note", m => m.Note, ControlKind.Multiline),
    ];

    private static readonly FormField<Memo>[] MemoFieldsLarge =
    [
        new("title", "catalog.pat.fld_title", m => m.Title, MaxLength: 80),
        new("list", "catalog.pat.fld_list", m => m.List),
        new("due", "catalog.pat.fld_due", m => m.Due),
        new("place", "catalog.pat.fld_place", m => "At home"),
        new("link", "catalog.pat.fld_link", m => "https://example.com/plants"),
        new("repeat", "catalog.pat.fld_repeat", m => "Every week"),
        new("note", "catalog.pat.fld_note", m => m.Note, ControlKind.Multiline),
        FormField<Memo>.Switch("remind", "catalog.pat.fld_remind", m => !m.Done, "catalog.pat.fld_remind_hint"),
    ];

    private static ListPage<Memo> MemoList(IReadOnlyList<Memo> items) => new(items, m => new RowSpec(m.Title, m.Due, StateBadge(m), m.Done ? Ic.Check : Ic.Bookmark, m.Done ? "c" : m.State == "Late" ? "d" : null, "/base/catalog"), "/base/catalog", "/base/catalog", "catalog.pat.new")
    {
        BarMoved = true,       // the list stands behind a dialog: its main action is in the top bar of the page, not written here
        SearchLabelKey = "catalog.pat.search",
        Filters = [new("/base/catalog", "catalog.pat.f_all", On: true, Count: 6), new("/base/catalog", "catalog.pat.f_open", Count: 4), new("/base/catalog", "catalog.pat.f_done", Count: 1)],
        FiltersLabelKey = "catalog.pat.search",
        EmptyTitleKey = "catalog.pat.empty_title", EmptyTextKey = "catalog.pat.empty_text",
    };

    [Example("Frame", "Pattern: list", "The list page: one main action in the top bar, a toolbar with search and filters, rows with two lines (name, key fact) and a state tag, an empty state, paging. The app gives items and a row spec.", typeof(ListPage<>), typeof(RowSpec), Id = "pattern-list")]
    private static IComponent PatternListExample()
    {
        // show
        return new ListPage<Memo>(Memos, m => new RowSpec(m.Title, m.Due, StateBadge(m), Ic.Bookmark, null, "/base/catalog"), "/base/catalog", "/base/catalog", "catalog.pat.new")
        {
            SearchLabelKey = "catalog.pat.search",
            Filters = [new("/base/catalog", "catalog.pat.f_all", On: true, Count: 6), new("/base/catalog", "catalog.pat.f_open", Count: 4), new("/base/catalog", "catalog.pat.f_done", Count: 1)],
        };
        // end
    }

    [Example("Frame", "Pattern: item", "The page of one item: facts on top, more sections, then the actions in one row (edit as a dialog, the main step, delete through a confirm dialog).", typeof(ItemPage<>), typeof(Fact), typeof(ItemSection), Id = "pattern-item")]
    private static IComponent PatternItemExample()
    {
        // show
        var m = Memos[0];
        return new ItemPage<Memo>(m,
            x => [new("catalog.pat.f_state", StateBadge(x)), new("catalog.pat.f_due", new Text(x.Due)), new("catalog.pat.f_list", new Text(x.List)), new("catalog.pat.f_added", new Text("Yesterday"))],
            "/base/catalog", "catalog.pat.mark_done", Ic.Check, "/base/catalog", "/base/catalog")
        { BackHref = "/base/catalog", Sections = [new("catalog.pat.note", new El(Tag.P, new Text(m.Note)))] };
        // end
    }

    [Example("Frame", "Pattern: small edit dialog", "The edit dialog, small: a few fields in one column, one Save, Delete set apart at the left; open over the page it came from, full screen on a phone.", typeof(FormDialog<>), typeof(FormField<>), Id = "pattern-dialog-small")]
    private static IComponent PatternDialogSmallExample()
    {
        // show
        return new El(Tag.Div,
            MemoList(Memos),
            new FormDialog<Memo>("catalog.pat.edit_title", Memos[0], MemoFieldsSmall, "/base/catalog", "/base/catalog") { Over = true, DeleteHref = "/base/catalog" });
        // end
    }

    [Example("Frame", "Pattern: large edit dialog", "The edit dialog, large: for a whole definition; the fields stand in two columns wide and in one on a phone, where it is full screen.", typeof(FormDialog<>), Id = "pattern-dialog-large")]
    private static IComponent PatternDialogLargeExample()
    {
        // show
        return new El(Tag.Div,
            MemoList(Memos),
            new FormDialog<Memo>("catalog.pat.edit_title", Memos[0], MemoFieldsLarge, "/base/catalog", "/base/catalog") { Large = true, Over = true, DeleteHref = "/base/catalog" });
        // end
    }

    [Example("Frame", "Pattern: form page", "A page with a form, only for long or complex work (a dialog is the default): one column, one Save in the top bar, problems at the field.", typeof(FormPage<>), Id = "pattern-form")]
    private static IComponent PatternFormExample()
    {
        // show
        var failed = Wrong("title", "required");
        return new FormPage<Memo>(new Memo("", "", "Friday", "Open", "", "Home", false), MemoFieldsSmall, "/base/catalog", "/base/catalog") { State = failed, NoteKey = "catalog.pat.page_note" };
        // end
    }

    private static readonly SettingsArea[] DemoAreas = DemoAreasOf();

    private static SettingsArea[] DemoAreasOf()
    {
        var s = FormState.Empty;
        return
        [
            new("look", "catalog.pat.area_look", "catalog.pat.area_look_sub", Ic.Eye, [new FormControl("lang", "catalog.pat.fld_lang", s, start: "English"), new FormSwitch("compact", "catalog.pat.fld_compact", s, true)]),
            new("notify", "catalog.pat.area_notify", "catalog.pat.area_notify_sub", Ic.Bell, [new FormSwitch("push", "catalog.pat.fld_push", s, true), new FormControl("from", "catalog.pat.fld_quiet_from", s, ControlKind.Time, start: "22:00"), new FormControl("to", "catalog.pat.fld_quiet_to", s, ControlKind.Time, start: "07:00")]),
            new("account", "catalog.pat.area_account", "catalog.pat.area_account_sub", Ic.Shield, [new FormControl("name", "catalog.pat.fld_name", s, start: "Alex Example")]),
        ];
    }

    [Example("Frame", "Pattern: settings", "Settings: a sidebar of areas beside the section on a wide screen; on a phone first the list of areas (this picture), then one section with a way back; one column of at most 720 px, one save per area.", typeof(SettingsPattern), typeof(SettingsArea), Id = "pattern-settings")]
    private static IComponent PatternSettingsExample()
    {
        // show
        return new SettingsPattern(DemoAreas, null, "/base/catalog?only=pattern-settings", "/base/catalog");
        // end
    }

    [Example("Frame", "Pattern: settings area", "The same settings with one area open: on a phone the section with its way back and its one save.", typeof(SettingsPattern), Id = "pattern-settings-area")]
    private static IComponent PatternSettingsAreaExample()
    {
        // show
        return new SettingsPattern(DemoAreas, "notify", "/base/catalog?only=pattern-settings", "/base/catalog");
        // end
    }

    [Example("Frame", "Pattern: setup step", "One step of the guided setup: the card with \"Step n of m\", the title, the fields, and the end row with Back and Next.", typeof(SetupStepPattern), Id = "pattern-setup")]
    private static IComponent PatternSetupExample()
    {
        // show
        var s = FormState.Empty;
        return new SetupStepPattern(2, 5, "catalog.pat.step_name", "catalog.pat.step_title",
            new IComponent[] { new FormControl("listname", "catalog.pat.fld_listname", s, start: "Things to remember"), new FormSwitch("showdone", "catalog.pat.fld_showdone", s, true) },
            "/base/catalog", "/base/catalog");
        // end
    }
}
