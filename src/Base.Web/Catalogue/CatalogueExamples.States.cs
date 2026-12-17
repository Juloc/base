using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>
/// SPIKE (UI plan step 5b, pictures only, never merged): the four states (loading, empty, error, disabled) as the parts show them today and as one proposed set. The "after" example wraps the same
/// content in <c>.states-after</c>, where Components/States/States.css holds the proposal; where the proposal needs other markup (an EmptyState instead of a bare sentence) the example writes that.
/// </summary>
internal static partial class CatalogueExamples
{
    private static El Btn(string kind, string key, params string[] more)
    {
        var e = new El(Tag.Button, new T(key)).Class("btn").Class(kind).Set(Attr.Type, "button");
        foreach (var m in more) e = m == "disabled" ? e.Flag(Attr.Disabled) : e.Class(m);
        return e;
    }

    private static El Skeleton(bool box = true) => new El(Tag.Div,
        new El(Tag.Span).Class("skeleton").Class("title").Set(Attr.AriaHidden, "true"),
        new El(Tag.Span).Class("skeleton").Set(Attr.AriaHidden, "true"),
        new El(Tag.Span).Class("skeleton").Class("short").Set(Attr.AriaHidden, "true")).Class(box ? "deferred-box" : "st-skel");

    private static El Cap(string text) => new El(Tag.P, new Text(text)).Class("muted");

    private static IComponent StatesPage(bool after, string which)
    {
        // ---- loading ----
        IComponent loading = new El(Tag.Div,
            Cap("Button that is sending"),
            new El(Tag.Div, Btn("go", "common.save", "busy"), Btn("", "common.save", "busy"), Btn("danger", "common.delete", "busy")).Class("cluster"),
            Cap("Part that arrives later"),
            Skeleton(),
            Cap(after ? "Notification panel (now a skeleton, dimmed)" : "Notification panel (a pulsing line of text, dimmed)"),
            after
                ? new El(Tag.Div, Skeleton(false)).Class("notice-panel").Set(Attr.Of("aria-busy"), "true")
                : new El(Tag.Div, new El(Tag.P, new Text("Loading notifications…")).Class("notice-loading")).Class("notice-panel").Set(Attr.Of("aria-busy"), "true"),
            Cap(after ? "Page or list that waits (now a skeleton)" : "Page or list that waits (a bare spinner)"),
            after
                ? Skeleton(false)
                : new El(Tag.Div, new El(Tag.Div).Class("spinner").Set(Attr.Role, "status")).Class("loading"),
            Cap("Form being sent (the fields stay)"),
            new El(Tag.Div, new El(Tag.Input).Class("input").Set(Attr.Type, "text").Set(Attr.Of("value"), "Water the plants")).Class("field").Set(Attr.Of("aria-busy"), "true")).Class("stack");

        // ---- empty ----
        Column<Row>[] cols = [new("catalog.table.name", static (ref Html h, Row r) => h.Text(r.Title))];
        IComponent TableEmpty() => after
            ? new Table<Row>([], cols, "catalog.empty.title") { Empty = new EmptyState(Ic.Inbox, "catalog.states.empty_table") }
            : new Table<Row>([], cols, "catalog.empty.title");
        IComponent Compact(string icon, string key, string old, string oldClass) => after
            ? new El(Tag.Div, new EmptyState(icon, key)).Class("st-compact")
            : new El(Tag.P, new Text(old)).Class(oldClass);
        IComponent empty = new El(Tag.Div,
            Cap("Empty state (list card)"),
            new EmptyState(Ic.Bookmark, "catalog.empty.title", "catalog.empty.text", "/base/catalog", "catalog.page.action"),
            Cap("Table without rows"),
            TableEmpty(),
            Cap("Day list without entries"),
            after
                ? new El(Tag.Div, new EmptyState(Ic.Calendar, "catalog.states.empty_day")).Class("st-compact")
                : new El(Tag.Div, new El(Tag.Div, new El(Tag.P, new Text("Nothing planned for this day.")).Class("empty-text")).Class("empty")).Class("day-empty"),
            Cap("Live feed without rows"),
            Compact(Ic.Bell, "catalog.states.empty_feed", "Nothing has happened yet.", "feed-empty"),
            Cap("Chart without data"),
            Compact(Ic.Activity, "catalog.states.empty_chart", "No data for this period.", "ch-empty")).Class("stack");

        // ---- error ----
        var state = Wrong("title", "required");
        El Retry() => new El(Tag.Button, new Text("Try again")).Class("btn").Class("sm").Class("ghost").Set(Attr.Type, "button");
        IComponent errors = new El(Tag.Div,
            Cap("Notice about the whole form"),
            Notice.Danger("catalog.notice.danger"),
            Cap("Field"),
            new Form(Here, new FormControl("title", "catalog.field.title", state, maxLength: 100).Required()),
            Cap("Job"),
            new El(Tag.Div,
                new El(Tag.P, new Icon(Ic.Alert), new Text("The job stopped: the disk is full.")).Class("job-error")).Class("job"),
            Cap("File drop"),
            after
                ? new El(Tag.P, new Icon(Ic.Alert), new Text("This file is too large.")).Class("drop-error")
                : new El(Tag.P, new Text("This file is too large.")).Class("drop-error"),
            Cap("Part that did not arrive"),
            after
                ? new El(Tag.Div, new Icon(Ic.Alert), new Text("This part could not be loaded."), Retry()).Class("st-line-error")
                : new El(Tag.Div, new El(Tag.P, new Text("This part could not be loaded.")).Class("deferred-failed"), Retry()).Class("stack"),
            Cap("Error page"),
            new ErrorCard(404)).Class("stack");

        // ---- disabled ----
        IComponent disabled = new El(Tag.Div,
            Cap("Buttons"),
            new El(Tag.Div, Btn("go", "common.save", "disabled"), Btn("", "common.edit", "disabled"), Btn("danger", "common.delete", "disabled"), Btn("ghost", "catalog.btn.quiet", "disabled")).Class("cluster"),
            Cap("Field"),
            new El(Tag.Div, new El(Tag.Input).Class("input").Set(Attr.Type, "text").Set(Attr.Of("value"), "A field that cannot be changed").Flag(Attr.Disabled)).Class("field"),
            Cap("Check box"),
            new El(Tag.Label, new El(Tag.Input).Set(Attr.Type, "checkbox").Flag(Attr.Disabled), new Text(" A check box that is off limits")).Class("check"),
            Cap("Chips (the second is not available)"),
            new El(Tag.Div,
                new El(Tag.Span, new Text("Chip")).Class("chip"),
                new El(Tag.Span, new Text("Chip, not available")).Class("chip").Set(Attr.Of("aria-disabled"), "true")).Class("cluster"),
            Cap("Menu items (the second is not available)"),
            new El(Tag.Div,
                new El(Tag.A, new Text("Open")).Class("menu-item").Set(Attr.Href, "/base/catalog"),
                new El(Tag.A, new Text("Export, not available")).Class("menu-item").Set(Attr.Of("aria-disabled"), "true").Set(Attr.Href, "/base/catalog"))).Class("stack");

        IComponent card = which switch
        {
            "loading" => new Card("catalog.states.loading", loading) { Id = "st-loading" },
            "empty" => new Card("catalog.states.empty", empty) { Id = "st-empty" },
            "error" => new Card("catalog.states.error", errors) { Id = "st-error" },
            _ => new Card("catalog.states.disabled", disabled) { Id = "st-disabled" },
        };
        var wrap = new El(Tag.Div, card).Class("stack");
        return after ? wrap.Class("states-after") : wrap.Class("states-before");
    }

    [Example("Messages", "State loading before", "SPIKE, never merged (UI plan step 5b): the state loading, as the parts show it today.", typeof(Notice))]
    private static IComponent StateLoadingBeforeExample()
    {
        // show
        return StatesPage(false, "loading");
        // end
    }

    [Example("Messages", "State loading after", "SPIKE, never merged (UI plan step 5b): the state loading, as one proposed set.", typeof(EmptyState))]
    private static IComponent StateLoadingAfterExample()
    {
        // show
        return StatesPage(true, "loading");
        // end
    }

    [Example("Messages", "State empty before", "SPIKE, never merged (UI plan step 5b): the state empty, as the parts show it today.", typeof(Notice))]
    private static IComponent StateEmptyBeforeExample()
    {
        // show
        return StatesPage(false, "empty");
        // end
    }

    [Example("Messages", "State empty after", "SPIKE, never merged (UI plan step 5b): the state empty, as one proposed set.", typeof(EmptyState))]
    private static IComponent StateEmptyAfterExample()
    {
        // show
        return StatesPage(true, "empty");
        // end
    }

    [Example("Messages", "State error before", "SPIKE, never merged (UI plan step 5b): the state error, as the parts show it today.", typeof(Notice))]
    private static IComponent StateErrorBeforeExample()
    {
        // show
        return StatesPage(false, "error");
        // end
    }

    [Example("Messages", "State error after", "SPIKE, never merged (UI plan step 5b): the state error, as one proposed set.", typeof(EmptyState))]
    private static IComponent StateErrorAfterExample()
    {
        // show
        return StatesPage(true, "error");
        // end
    }

    [Example("Messages", "State disabled before", "SPIKE, never merged (UI plan step 5b): the state disabled, as the parts show it today.", typeof(Notice))]
    private static IComponent StateDisabledBeforeExample()
    {
        // show
        return StatesPage(false, "disabled");
        // end
    }

    [Example("Messages", "State disabled after", "SPIKE, never merged (UI plan step 5b): the state disabled, as one proposed set.", typeof(EmptyState))]
    private static IComponent StateDisabledAfterExample()
    {
        // show
        return StatesPage(true, "disabled");
        // end
    }
}
