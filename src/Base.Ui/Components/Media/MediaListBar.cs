namespace Base.Ui;

/// <summary>
/// The bar of a media list page, ONE row on a wide screen: the search field (a pill), the list tabs as one segmented track (the kit's <see cref="Capsule"/>, the current one the white key), then the filter button (its address opens a
/// <see cref="FilterSheet"/>; <see cref="FilterCount"/> is the number of filters on), the sort split button (the current field with its arrow; the other fields are its choices, links), the direction (an arrow, icon only) and the view button.
/// A GET form, so the search works without script and every other control is a link. On a phone (narrow bar) there are two rows at most: the tabs (the track scrolls sideways), then the buttons; the search field hides behind a round search key at the start of the buttons' row (a link to the field, which shows over the full width while it is the target, has focus or holds a query).
/// A control without its property is not written.
/// </summary>
/// <param name="action">Where the search form goes (GET, <c>?q=</c> by <see cref="SearchName"/>).</param>
/// <param name="tabsLabelKey">The text key naming the tabs for a screen reader.</param>
/// <param name="tabs">The list tabs (links; the page marks the current one).</param>
public sealed class MediaListBar(string action, string tabsLabelKey, params NavLink[] tabs) : IComponent
{
    public string SearchName { get; init; } = "q";

    /// <summary>What the search field holds; null for the empty field.</summary>
    public string? Query { get; init; }

    /// <summary>Hidden fields the form keeps while searching (the sort, the filters), as in the kit's <see cref="Toolbar"/>.</summary>
    public IReadOnlyList<(string Name, string Value)> Keep { get; init; } = [];

    /// <summary>The address of the filter button (<c>FilterSheet.Opener(id)</c>); null for none. <see cref="FilterCount"/> shows a number on it while more than 0.</summary>
    public string? FilterHref { get; init; }
    public int FilterCount { get; init; }

    /// <summary>The sort split button: the main part is the current field (<see cref="SplitChoice.TextKey"/> its name, <see cref="SplitChoice.Href"/> its address), the choices are the other fields (links); null for none.</summary>
    public SplitChoice? Sort { get; init; }
    public SplitChoice[] SortMore { get; init; } = [];

    /// <summary>The address that reverses the sort (the arrow, icon only); <see cref="Descending"/> turns the arrow. Null for none.</summary>
    public string? DirectionHref { get; init; }
    public bool Descending { get; init; } = true;

    /// <summary>The address of the view button (<c>BottomSheet.Opener(id)</c> of the page's view sheet); null for none.</summary>
    public string? ViewHref { get; init; }

    public void Write(ref Html h)
    {
        Form.Begin(ref h, action, "media-bar", get: true);
        h.Set(Attr.Role, "search"); h.AttrT(Attr.AriaLabel, "media.bar.label");
        foreach (var (name, value) in Keep) { h.Open(Tag.Input); h.Set(Attr.Type, "hidden"); h.Set(Attr.NameOf, name); h.Set(Attr.Value, value); }
        h.Open(Tag.Div); h.Class("media-bar-row"u8);
        h.Open(Tag.Div); h.Class("search"u8); h.Class("media-bar-search"u8); h.Set(Attr.Id, "media-bar-search"); Icon.Write(ref h, Ic.Search);
        h.Open(Tag.Input); h.Class("input"u8); h.Set(Attr.Type, "search"); h.Set(Attr.NameOf, SearchName); h.Set(Attr.Value, Query ?? "");
        h.AttrT(Attr.Placeholder, "media.bar.search"); h.AttrT(Attr.AriaLabel, "media.bar.search"); h.Set(PartWords.EnterKeyHint, "search"); h.Set(Attr.Autocomplete, "off");
        h.Close(Tag.Input);
        h.Close(Tag.Div);
        if (tabs.Length > 0) new Capsule(tabsLabelKey, tabs).Write(ref h);
        h.Open(Tag.Div); h.Class("media-bar-tools"u8);
        h.Open(Tag.Span); h.Class("media-bar-find"u8);     // a narrow bar: the key that shows the search field (the field is the :target)
        new LinkButton("#media-bar-search", "media.bar.search", ButtonKind.Neutral) { IconName = Ic.Search, IconOnly = true }.Write(ref h);
        h.Close(Tag.Span);
        if (FilterHref is not null)
        {
            h.Open(Tag.A); ButtonLook.Classes(ref h, ButtonKind.Neutral, iconOnly: false, wide: false); h.Class("media-bar-filter"u8); h.Set(Attr.Href, FilterHref);
            Icon.Write(ref h, Ic.Sliders);
            h.Open(Tag.Span); h.T("media.bar.filter"); h.Close(Tag.Span);
            if (FilterCount > 0) { h.Open(Tag.Span); h.Class("list-bar-count"u8); h.Number(FilterCount); h.Close(Tag.Span); }
            h.Close(Tag.A);
        }
        if (Sort is { } sort) new SplitButton(sort, SortMore) { Kind = ButtonKind.Neutral, Below = true }.Write(ref h);
        if (DirectionHref is not null)
        {
            h.Open(Tag.Span); h.Class("media-bar-dir"u8); if (!Descending) h.Class("asc"u8);
            new LinkButton(DirectionHref, "media.bar.direction", ButtonKind.Neutral) { IconName = Descending ? Ic.ArrowDown : Ic.ArrowUp, IconOnly = true }.Write(ref h);
            h.Close(Tag.Span);
        }
        if (ViewHref is not null)
        {
            h.Open(Tag.Span); h.Class("media-bar-view"u8);
            new LinkButton(ViewHref, "media.bar.view", ButtonKind.Neutral) { IconName = Ic.Grid }.Write(ref h);
            h.Close(Tag.Span);
        }
        h.Close(Tag.Div);
        h.Close(Tag.Div);
        h.Close(Tag.Form);
    }
}
