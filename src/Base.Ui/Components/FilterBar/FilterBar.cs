namespace Base.Ui;

/// <summary>The kinds of filter a <see cref="FilterBar"/> holds: a choice from a list (a dropdown), a range of two dates, a yes or no, and several choices from a list of check boxes.</summary>
public enum FilterKind { Select, Range, Toggle, Multi }

/// <summary>
/// One filter of a <see cref="FilterBar"/>: its kind, its name(s) in the address, its words (a text key) and what is chosen now (the page reads that from its own address). Made with the four factories; a filter
/// is <see cref="Active"/> when something is chosen that changes the list.
/// </summary>
public sealed class FilterItem
{
    public FilterKind Kind { get; private init; }
    public string Name { get; private init; } = "";
    public string Name2 { get; private init; } = "";
    public string LabelKey { get; private init; } = "";
    public Choice[] Choices { get; private init; } = [];
    public CheckRow[] Rows { get; private init; } = [];
    public string Value { get; private init; } = "";
    public string Value2 { get; private init; } = "";
    public bool On { get; private init; }

    /// <summary>For a <see cref="FilterKind.Select"/>: the value that means "no filter" ("all"); the value of the address once the filter is taken off. Empty: the filter is dropped from the address.</summary>
    public string Neutral { get; private init; } = "";

    /// <summary>A choice from a list. <paramref name="value"/> is the chosen value (empty: none); <paramref name="neutral"/> is the one that filters nothing.</summary>
    public static FilterItem Select(string name, string labelKey, Choice[] choices, string value, string neutral = "") =>
        new() { Kind = FilterKind.Select, Name = name, LabelKey = labelKey, Choices = choices, Value = value, Neutral = neutral };

    /// <summary>A range of two days, each an ISO date (<c>2026-12-31</c>) or empty.</summary>
    public static FilterItem Range(string fromName, string toName, string labelKey, string from, string to) =>
        new() { Kind = FilterKind.Range, Name = fromName, Name2 = toName, LabelKey = labelKey, Value = from, Value2 = to };

    /// <summary>A yes or no: the box posts <c>1</c> when ticked.</summary>
    public static FilterItem Toggle(string name, string labelKey, bool on) => new() { Kind = FilterKind.Toggle, Name = name, LabelKey = labelKey, On = on };

    /// <summary>Several choices (check boxes that share the name); <see cref="CheckRow.On"/> says which are chosen.</summary>
    public static FilterItem Multi(string name, string labelKey, CheckRow[] rows) => new() { Kind = FilterKind.Multi, Name = name, LabelKey = labelKey, Rows = rows };

    public bool Active => Kind switch
    {
        FilterKind.Select => Value.Length > 0 && Value != Neutral,
        FilterKind.Range => Value.Length > 0 || Value2.Length > 0,
        FilterKind.Toggle => On,
        _ => Rows.Any(r => r.On),
    };

    /// <summary>The name and value pairs this filter puts into the address (what is chosen, also a choice that filters nothing, so a link keeps it).</summary>
    internal IEnumerable<(string Name, string Value)> Pairs()
    {
        switch (Kind)
        {
            case FilterKind.Select: if (Value.Length > 0) yield return (Name, Value); break;
            case FilterKind.Range:
                if (Value.Length > 0) yield return (Name, Value);
                if (Value2.Length > 0) yield return (Name2, Value2);
                break;
            case FilterKind.Toggle: if (On) yield return (Name, "1"); break;
            default: foreach (var r in Rows) if (r.On) yield return (Name, r.Value); break;
        }
    }
}

/// <summary>
/// The bar above a list with real filters (decision of 19 Dec, from the owner: "a filter can be a combobox, a check box, a date and so on"): the search field, a choice, a range of dates, a yes or no and a list of check
/// boxes, and "Reset". It is a form with method get, so every filter lives in the address, a reload shows the same list and it works without script (PAGE-01); each link (the x of an active filter, Reset) is the
/// address without it and keeps <see cref="Keep"/> (a sort and so on). The controls are the kit's own (<see cref="FormSelect"/>, <see cref="FormControl"/> with a date, <see cref="FormCheck"/>, <see cref="CheckList"/>).
/// <see cref="Look"/> (temporary, until the owner picks one; class <c>fb-1</c> to <c>fb-3</c>): 1 a raised pill per filter that opens a small dropdown with its control, 2 one "Filter (n)" button that opens a side
/// panel (a bottom sheet on a phone) with the controls stacked, the active ones as chips under the bar, 3 every control visible in one set-in row (on a phone behind the same button as 2).
/// </summary>
/// <param name="labelKey">The name of the bar for a screen reader (a text key).</param>
/// <param name="path">Where the form asks: the path of the list page.</param>
/// <param name="filters">The filters, in the order they stand.</param>
public sealed class FilterBar(string labelKey, string path, FilterItem[] filters) : IComponent
{
    /// <summary>The query value that opens the side panel of look 2 (<c>?panel=filter</c>).</summary>
    public const string PanelValue = "filter";

    private const string SheetId = "filter-sheet";

    internal string Path => path;
    internal FilterItem[] Filters => filters;

    public string SearchName { get; init; } = "q";
    public string SearchValue { get; init; } = "";
    public string? SearchPlaceholderKey { get; init; }
    public string SearchLabelKey { get; init; } = "common.search";

    /// <summary>The other parts of the address (a sort, the look) that every link and the form keep.</summary>
    public IReadOnlyList<(string Name, string Value)> Keep { get; init; } = [];

    /// <summary>TEMPORARY: the look, 1 to 3 (see the class); anything else is 1.</summary>
    public int Look { get; init; } = 1;

    /// <summary>Whether the side panel of look 2 is open (the page's address says so, <c>?panel=filter</c>).</summary>
    public bool PanelOpen { get; init; }

    private int Shape => Look is 2 or 3 ? Look : 1;

    private int ActiveCount() { var n = 0; foreach (var f in filters) if (f.Active) n++; return n; }

    /// <summary>The address of this list: the kept parts, the search and the filters; with <paramref name="without"/> left out (a filter taken off), or nothing but the kept parts (<paramref name="reset"/>).</summary>
    private string Address(FilterItem? without = null, bool reset = false, string? more = null)
    {
        var parts = new List<string>(8);
        foreach (var (n, v) in Keep) parts.Add(Esc(n, v));
        if (!reset && SearchValue.Length > 0) parts.Add(Esc(SearchName, SearchValue));
        foreach (var f in filters)
        {
            if (f == without || reset) { if (f.Kind == FilterKind.Select && f.Neutral.Length > 0) parts.Add(Esc(f.Name, f.Neutral)); continue; }
            foreach (var (n, v) in f.Pairs()) parts.Add(Esc(n, v));
        }
        if (more is not null) parts.Add(more);
        return parts.Count == 0 ? path : path + "?" + string.Join('&', parts);
    }

    private static string Esc(string name, string value) => name + "=" + Uri.EscapeDataString(value);

    private static void Hidden(ref Html h, string name, string value) { h.Open(Tag.Input); h.Set(Attr.Type, "hidden"); h.Set(Attr.NameOf, name); h.Set(Attr.Value, value); }

    /// <summary>The words of an active filter ("State: Open", "Due: From 2026-12-01", "Created: This week, Older"), plain; the writer encodes them.</summary>
    private static string Words(ref Html h, FilterItem f)
    {
        var label = h.Plain(f.LabelKey);
        switch (f.Kind)
        {
            case FilterKind.Select:
                foreach (var c in f.Choices) if (c.Value == f.Value) return label + ": " + (c.Text ?? h.Plain(c.TextKey));
                return label + ": " + f.Value;
            case FilterKind.Range:
                var range = f.Value.Length > 0 && f.Value2.Length > 0 ? f.Value + " – " + f.Value2
                    : f.Value.Length > 0 ? h.Plain("filterbar.from").Replace("{v}", f.Value, StringComparison.Ordinal) : h.Plain("filterbar.until").Replace("{v}", f.Value2, StringComparison.Ordinal);
                return label + ": " + range;
            case FilterKind.Toggle: return label;
            default:
                var words = new List<string>(f.Rows.Length);
                foreach (var r in f.Rows) if (r.On) words.Add(r.Text ?? h.Plain(r.TextKey!));
                return label + ": " + string.Join(", ", words);
        }
    }

    private ToolbarChip[] ActiveChips(ref Html h)
    {
        var chips = new List<ToolbarChip>(filters.Length);
        foreach (var f in filters) if (f.Active) chips.Add(new ToolbarChip(Words(ref h, f), Address(f)));
        return [.. chips];
    }

    public void Write(ref Html h)
    {
        h.Use("c/FilterBar.js");
        h.Open(Tag.Div); h.Class("fbar"u8); h.Class(Shape == 1 ? "fb-1"u8 : Shape == 2 ? "fb-2"u8 : "fb-3"u8);
        Form.Begin(ref h, path, "fb-form", get: true);
        h.Set(Attr.Role, "search"); h.AttrT(Attr.AriaLabel, labelKey);
        foreach (var (n, v) in Keep) Hidden(ref h, n, v);
        if (Shape == 2) foreach (var f in filters) foreach (var (n, v) in f.Pairs()) Hidden(ref h, n, v);      // look 2: the bar holds only the search, so a search keeps the filters
        h.Open(Tag.Div); h.Class("fb-top"u8);
        Toolbar.WriteSearch(ref h, SearchName, SearchValue, SearchPlaceholderKey, SearchLabelKey);
        if (Shape == 2) OpenButton(ref h, "fb-open-side"u8, Address(more: "panel=" + PanelValue));
        if (Shape is 2 or 3) OpenButton(ref h, "fb-open-sheet"u8, "#" + SheetId);
        h.Close(Tag.Div);
        if (Shape == 1) Pills(ref h);
        else if (Shape == 3) OpenRow(ref h);
        h.Close(Tag.Form);
        if (Shape is 2 or 3)
        {
            h.Open(Tag.Div); h.Class("fb-chips"u8); Toolbar.WriteChips(ref h, ActiveChips(ref h)); h.Close(Tag.Div);
            new BottomSheet(SheetId, "filterbar.title", new Controls(this, "fbs-", false)).Write(ref h);
            if (Shape == 2 && PanelOpen) new SidePanel(Address(), new Controls(this, "fbp-", true)) { TitleKey = "filterbar.title" }.Write(ref h);
        }
        h.Close(Tag.Div);
    }

    private void OpenButton(ref Html h, ReadOnlySpan<byte> cls, string href)
    {
        var n = ActiveCount();
        h.Open(Tag.A); h.Class("btn"u8); h.Class("fb-open"u8); h.Class(cls); h.Set(Attr.Href, href);
        Icon.Write(ref h, Ic.Sliders);
        h.Open(Tag.Span); h.T("filterbar.title"); h.Close(Tag.Span);
        if (n > 0) { h.Open(Tag.Span); h.Class("list-bar-count"u8); h.Number(n); h.Close(Tag.Span); }
        h.Close(Tag.A);
    }

    // look 1: a pill per filter; an active one is a raised white pill with its value and an x, an inactive one is plain text like a side menu item; the pill opens a small dropdown (a details element: no script needed)
    private void Pills(ref Html h)
    {
        h.Open(Tag.Div); h.Class("fb-pills"u8); h.Set(Attr.Role, "group");
        foreach (var f in filters)
        {
            var active = f.Active;
            h.Gap(); h.Open(Tag.Span); h.Class("fb-pill"u8); if (active) h.Class("on"u8);
            h.Open(Tag.Details); h.Set(Attr.NameOf, "fb-pop");
            h.Open(Tag.Summary); h.Class("fb-sum"u8);
            h.Open(Tag.Span); if (active) h.Text(Words(ref h, f)); else h.T(f.LabelKey); h.Close(Tag.Span);
            Icon.Write(ref h, Ic.Down);
            h.Close(Tag.Summary);
            h.Open(Tag.Div); h.Class("fb-pop"u8);
            Control(ref h, f, "fb-");
            Button.Primary("filterbar.apply").Write(ref h);
            h.Close(Tag.Div);
            h.Close(Tag.Details);
            if (active)
            {
                var words = Words(ref h, f);
                h.Open(Tag.A); h.Class("fb-x"u8); h.Set(Attr.Href, Address(f));
                Icon.Write(ref h, Ic.X);
                h.Open(Tag.Span); h.Class("sr-only"u8); h.T("toolbar.remove", "name", words); h.Close(Tag.Span);
                h.Close(Tag.A);
            }
            h.Close(Tag.Span);
        }
        Reset(ref h);
        h.Close(Tag.Div);
    }

    // look 3: every control in one row, set in; it wraps; on a phone the row is hidden and the same controls are in the sheet
    private void OpenRow(ref Html h)
    {
        h.Open(Tag.Div); h.Class("fb-row"u8); h.Set(Attr.Role, "group"); h.AttrT(Attr.AriaLabel, "filterbar.title");
        foreach (var f in filters) Control(ref h, f, "fb-");
        h.Open(Tag.Div); h.Class("fb-actions"u8);
        Button.Primary("filterbar.apply").Write(ref h);
        Reset(ref h);
        h.Close(Tag.Div);
        h.Close(Tag.Div);
    }

    private void Reset(ref Html h)
    {
        h.Open(Tag.A); h.Class("btn"u8); h.Class("ghost"u8); h.Class("fb-reset"u8); h.Set(Attr.Href, Address(reset: true)); h.T("filterbar.reset"); h.Close(Tag.A);
    }

    /// <summary>The control of one filter, in the kit's own parts; <paramref name="prefix"/> keeps the ids apart when the bar, the sheet and the panel hold the same filter.</summary>
    private static void Control(ref Html h, FilterItem f, string prefix)
    {
        switch (f.Kind)
        {
            case FilterKind.Select:
                new FormSelect(f.Name, f.LabelKey, FormState.Empty, f.Choices, f.Value.Length > 0 ? f.Value : f.Neutral) { Dropdown = true, Id = prefix + f.Name }.Write(ref h);
                break;
            case FilterKind.Range:
                // one label for both fields, beside them on one line: "Due [from] – [to]" (the two fields have their own names for a screen reader and say From and To when empty)
                h.Open(Tag.Div); h.Class("fb-range"u8); h.Set(Attr.Role, "group"); h.AttrT(Attr.AriaLabel, f.LabelKey);
                h.Open(Tag.Span); h.Class("field-label"u8); h.Class("fb-lab"u8); h.T(f.LabelKey); h.Close(Tag.Span);
                h.Open(Tag.Div); h.Class("fb-range-pair"u8);
                new FormControl(f.Name, "filterbar.range_from", FormState.Empty, ControlKind.Date, 0, f.Value).Id(prefix + f.Name).LabelHidden().Write(ref h);
                h.Open(Tag.Span); h.Class("fb-dash"u8); h.Set(Attr.AriaHidden, "true"); h.Text("–"); h.Close(Tag.Span);
                new FormControl(f.Name2, "filterbar.range_to", FormState.Empty, ControlKind.Date, 0, f.Value2).Id(prefix + f.Name2).LabelHidden().Write(ref h);
                h.Close(Tag.Div);
                h.Close(Tag.Div);
                break;
            case FilterKind.Toggle:
                new FormCheck(f.Name, f.LabelKey, FormState.Empty, f.On).Write(ref h);
                break;
            default:
                // several choices: ONE field that opens a list of check boxes (the base's dropdown with Multiple); the same name once per tick, so the address is as it was with the check boxes
                var choices = new Choice[f.Rows.Length];
                var chosen = new List<string>(f.Rows.Length);
                for (var i = 0; i < f.Rows.Length; i++) { choices[i] = new Choice(f.Rows[i].Value, f.Rows[i].TextKey ?? "", Text: f.Rows[i].Text); if (f.Rows[i].On) chosen.Add(f.Rows[i].Value); }
                new FormSelect(f.Name, f.LabelKey, FormState.Empty, choices) { Dropdown = true, Multiple = true, Chosen = chosen, Id = prefix + f.Name }.Write(ref h);
                break;
        }
    }

    // the controls stacked as a form: in the side panel and in the sheet (own form: the bar's form holds the search, which is kept as a hidden field)
    private sealed class Controls(FilterBar bar, string prefix, bool panel) : IComponent
    {
        public void Write(ref Html h)
        {
            Form.Begin(ref h, bar.Path, "fb-stack", get: true);
            foreach (var (n, v) in bar.Keep) Hidden(ref h, n, v);
            if (bar.SearchValue.Length > 0) Hidden(ref h, bar.SearchName, bar.SearchValue);
            if (panel) Hidden(ref h, "panel", PanelValue);
            foreach (var f in bar.Filters) Control(ref h, f, prefix);
            h.Open(Tag.Div); h.Class("fb-actions"u8);
            Button.Primary("filterbar.apply").Write(ref h);
            bar.Reset(ref h);
            h.Close(Tag.Div);
            h.Close(Tag.Form);
        }
    }
}
