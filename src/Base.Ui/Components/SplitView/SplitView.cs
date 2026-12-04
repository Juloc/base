namespace Base.Ui;

/// <summary>
/// One entry of the list of a <see cref="SplitView"/>: a link to the page of the entry (its title, an optional second line, the entry the page shows marked with <c>aria-current</c>). The words are data (a title), so they are encoded.
/// </summary>
public readonly record struct SplitItem(string Href, string Title, string? Sub = null, bool Current = false);

/// <summary>
/// A list with its detail side by side (SHELL-05, decision 374): on a wide screen (from 1024 px) the list stands on the left and the detail on the right and each scrolls on its own, so a person goes through the entries without leaving the list;
/// on a phone the detail is its own page as ever (the page shows only the detail, the list is the page before it). It is for the page OF the entry: the list is the same list the person came from, the entry shown is marked, and every entry is a real link,
/// so the page works without script and with it alike (PAGE-01). The app uses ONE class: <c>new SplitView("items.title", items, detail)</c> in the page that shows one entry, with the page <see cref="PageBody.Layout"/> left as <c>stack</c>
/// (not <c>narrow</c>: the page uses the width).
/// </summary>
/// <param name="labelKey">The name of the list for a screen reader (<c>aria-label</c>).</param>
/// <param name="items">The entries of the list, in the order the person knows them.</param>
/// <param name="detail">What the right side shows: the usual parts of the page of one entry.</param>
public sealed class SplitView(string labelKey, IReadOnlyList<SplitItem> items, IComponent detail) : IComponent
{
    /// <summary>A text key shown in the list when it is empty (the entry may be the only one); none: nothing.</summary>
    public string? EmptyKey { get; init; }

    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("split"u8);
        h.Open(Tag.Nav); h.Class("split-list"u8); h.AttrT(Attr.AriaLabel, labelKey);
        foreach (var item in items)
        {
            h.Open(Tag.A); h.Class("split-item"u8); h.Set(Attr.Href, item.Href); if (item.Current) h.Set(Attr.AriaCurrent, "true");
            h.Open(Tag.Span); h.Text(item.Title); if (item.Sub is not null) { h.Open(Tag.Span); h.Class("split-sub"u8); h.Text(item.Sub); h.Close(Tag.Span); } h.Close(Tag.Span);
            h.Close(Tag.A);
        }
        if (items.Count == 0 && EmptyKey is not null) { h.Open(Tag.P); h.Class("split-empty"u8); h.T(EmptyKey); h.Close(Tag.P); }
        h.Close(Tag.Nav);
        h.Open(Tag.Div); h.Class("split-detail"u8); h.Class("stack"u8);
        detail.Write(ref h);
        h.Close(Tag.Div);
        h.Close(Tag.Div);
    }
}
