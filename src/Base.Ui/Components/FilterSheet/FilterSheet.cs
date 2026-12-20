namespace Base.Ui;

/// <summary>One choice of a <see cref="FilterGroup"/>: the value it sends, its words (a text key or a text of the data), whether it is chosen, and how many entries it would show.</summary>
public readonly record struct FilterOption(string Value, string? TextKey, bool On = false, string? Text = null, int? Count = null);

/// <summary>
/// A group of choices in a <see cref="FilterSheet"/>: <paramref name="Name"/> is the field they send, <paramref name="LabelKey"/> names the group. One choice (<paramref name="Multi"/> false) is a radio group,
/// with <paramref name="AnyKey"/> as a first choice that sends the name with an empty value ("All", <c>?status=</c>): the page reads an empty value as no filter, as it does an absent one, and the count and the reset link count it as none; several are check boxes under one name, so the address carries the name once for each (<c>?tag=a&amp;tag=b</c>).
/// </summary>
public sealed record FilterGroup(string Name, string LabelKey, FilterOption[] Options, bool Multi = false, string? AnyKey = null);

/// <summary>A number range in a <see cref="FilterSheet"/> (the year from and to, a rating from): two number fields side by side (<see cref="FieldPair"/>, <see cref="FormControl"/>) named <paramref name="FromName"/> and <paramref name="ToName"/>, bounded by <paramref name="Min"/> and <paramref name="Max"/>, with the values now chosen (null: empty). A single bound (a rating from) leaves <paramref name="ToName"/> null.</summary>
public sealed record FilterRange(string FromName, string? ToName, string LabelKey, int Min, int Max, int? From = null, int? To = null);

/// <summary>
/// The filters of a list: groups of choices drawn as chips (<see cref="Chips"/>' look: real radio buttons and check boxes, so the keys and a screen reader work as they do everywhere), an "Apply" button, "Reset" and how many
/// entries the filter shows now. It is a <see cref="BottomSheet"/> (decision 732) that a link opens by the address: <see cref="Opener"/> is the address a <see cref="ToolbarFilter"/> or a button leads to; the form is a GET form,
/// so the choice lands in the address of the list and a reload shows the same list, with no script (PAGE-01). On a phone the sheet rises from the bottom edge, on a wide window it stands centred like a dialog.
/// <see cref="Keep"/> carries the rest of the address (a search, a sort) as hidden fields; <see cref="ResetHref"/> is the address of the list without the filters. Write the sheet outside the toolbar's form.
/// </summary>
public sealed class FilterSheet(string id, string titleKey, string action, params FilterGroup[] groups) : IComponent
{
    /// <summary>Number ranges, written after the groups of choices.</summary>
    public FilterRange[] Ranges { get; init; } = [];

    /// <summary>The address that opens the sheet with this id.</summary>
    public static string Opener(string id) => BottomSheet.Opener(id);

    /// <summary>The other parts of the address, sent again as hidden fields.</summary>
    public IReadOnlyList<(string Name, string Value)> Keep { get; init; } = [];

    /// <summary>The list without its filters; the "Reset" link. Null leaves the link out.</summary>
    public string? ResetHref { get; init; }

    /// <summary>How many entries the list shows with the filters as they stand (written in the foot).</summary>
    public int? Count { get; init; }

    public void Write(ref Html h) => new BottomSheet(id, titleKey, new Body(this, action, groups)).Write(ref h);

    private sealed class Body(FilterSheet s, string action, FilterGroup[] groups) : IComponent
    {
        public void Write(ref Html h)
        {
            Form.Begin(ref h, action, "filter-form", get: true);
            for (var i = 0; i < s.Keep.Count; i++) { h.Open(Tag.Input); h.Set(Attr.Type, "hidden"); h.Set(Attr.NameOf, s.Keep[i].Name); h.Set(Attr.Value, s.Keep[i].Value); }
            foreach (var g in groups) WriteGroup(ref h, g);
            foreach (var r in s.Ranges) WriteRange(ref h, r);
            h.Open(Tag.Div); h.Class("sheet-foot"u8); h.Class("filter-foot"u8);
            if (s.Count is { } n) { h.Open(Tag.Span); h.Class("filter-count"u8); h.Set(Attr.Role, "status"); h.T("filter.count", ("n", n)); h.Close(Tag.Span); }
            if (s.ResetHref is { } reset) new LinkButton(reset, "filter.reset", ButtonKind.Quiet).Write(ref h);
            new Button("filter.apply", ButtonKind.Primary).Write(ref h);
            h.Close(Tag.Div);
            h.Close(Tag.Form);
        }

        private static void WriteRange(ref Html h, FilterRange r)
        {
            h.Open(Tag.Div); h.Class("filter-group"u8); h.Set(Attr.Role, "group"); h.AttrT(Attr.AriaLabel, r.LabelKey);
            if (r.ToName is not null) { h.Open(Tag.Span); h.Class("field-label"u8); h.Set(Attr.AriaHidden, "true"); h.T(r.LabelKey); h.Close(Tag.Span); }
            var from = new FormControl(r.FromName, r.ToName is null ? r.LabelKey : "filter.from", FormState.Empty, ControlKind.Number, 0, r.From?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "").Range(Num(r.Min), Num(r.Max));
            if (r.ToName is null) { from.Write(ref h); }
            else
            {
                var to = new FormControl(r.ToName, "filter.to", FormState.Empty, ControlKind.Number, 0, r.To?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "").Range(Num(r.Min), Num(r.Max));
                new FieldPair(from, to).Write(ref h);
            }
            h.Close(Tag.Div);
        }

        private static string Num(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static void WriteGroup(ref Html h, FilterGroup g)
        {
            h.Open(Tag.Div); h.Class("filter-group"u8); h.Set(Attr.Role, "group"); h.AttrT(Attr.AriaLabel, g.LabelKey);
            h.Open(Tag.Span); h.Class("field-label"u8); h.Set(Attr.AriaHidden, "true"); h.T(g.LabelKey); h.Close(Tag.Span);
            h.Open(Tag.Div); h.Class("chips"u8); h.Class("wraps"u8);
            var none = !g.Options.Any(o => o.On);
            if (!g.Multi && g.AnyKey is not null) WriteChoice(ref h, g, new FilterOption("", g.AnyKey, none));
            foreach (var o in g.Options) WriteChoice(ref h, g, o);
            h.Close(Tag.Div);
            h.Close(Tag.Div);
        }

        private static void WriteChoice(ref Html h, FilterGroup g, FilterOption o)
        {
            h.Gap(); h.Open(Tag.Label); h.Class("chip"u8); if (o.On) h.Class("on"u8);
            h.Open(Tag.Input); h.Class("sr-only"u8); h.Set(Attr.Type, g.Multi ? "checkbox" : "radio"); h.Set(Attr.NameOf, g.Name); h.Set(Attr.Value, o.Value); if (o.On) h.Flag(Attr.Checked); h.Close(Tag.Input);
            h.Open(Tag.Span); PartWords.Put(ref h, o.TextKey, o.Text); h.Close(Tag.Span);
            if (o.Count is { } c) { h.Gap(); h.Open(Tag.Span); h.Class("chip-count"u8); h.Number(c); h.Close(Tag.Span); }
            h.Close(Tag.Label);
        }
    }
}
