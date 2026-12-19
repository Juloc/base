namespace Base.Ui;

/// <summary>The heart of a <see cref="MediaCard"/>: a small post form with one button that is <c>aria-pressed</c> while liked; it posts the state it asks for (<c>liked=true</c> or <c>liked=false</c>) with the given hidden fields.</summary>
public sealed record MediaHeart(string Action, bool On, params (string Name, string Value)[] Fields)
{
    /// <summary>The name of the posted field.</summary>
    public const string Field = "liked";

    /// <summary>What the person asked for: true to like, false to take the like away.</summary>
    public static bool Wanted(FormData form) => form.Get(Field) == "true";
}

/// <summary>
/// A poster card for a medium (a film, a book, a game): the picture runs to the card's edge at the ratio 2:3 and is a raised plate (the material of DESIGN-LANGUAGE.md); under it stand up to two lines of title, then the kind with its icon and the year,
/// and the "..." menu. The title is the one link of the card (it is stretched over the whole card, so a tap anywhere opens the detail); the heart, the check box and the menu are separate controls above it.
/// <see cref="Overlay"/> is a line at the foot of the picture (a play icon and "S1 E7, 12 min left") and <see cref="Progress"/> (whole percent) a bar under it; <see cref="Heart"/> adds the heart toggle at the top right;
/// <see cref="SelectName"/> adds a check box at the top left that shows on hover or focus (and always while <see cref="Selecting"/>); <see cref="Rank"/> puts the large number beside the picture (a top ten).
/// Without <see cref="Image"/> the picture is a quiet tile with the kind's icon. Texts of the data (title, kind, year) are written escaped.
/// </summary>
public sealed class MediaCard(string title, string href) : IComponent
{
    private static readonly Attr Loading = Attr.Of("loading"), Decoding = Attr.Of("decoding");

    /// <summary>The address of the poster; null for the quiet tile with the kind's icon.</summary>
    public string? Image { get; init; }

    /// <summary>The kind in words from the data ("Film", "Series", "Book") and its icon from the sprite.</summary>
    public string? Kind { get; init; }
    public string KindIcon { get; init; } = Ic.Video;
    public string? Year { get; init; }

    /// <summary>The line at the foot of the picture ("S1 E7 - 12 min left") with a play icon; null for none.</summary>
    public string? Overlay { get; init; }
    public string OverlayIcon { get; init; } = "play";

    /// <summary>Whole percent 0 to 100 of a bar under the overlay line; null for none.</summary>
    public int? Progress { get; init; }

    public MediaHeart? Heart { get; init; }

    /// <summary>The text key of the menu button's name, and its lines; null for no menu.</summary>
    public MenuItem[]? MenuItems { get; init; }

    /// <summary>The name of a check box to choose this card (the page wraps the cards in its form); null for none. <see cref="Value"/> is what it posts.</summary>
    public string? SelectName { get; init; }
    public string? Value { get; init; }
    public bool Selecting { get; init; }
    public bool Selected { get; init; }

    /// <summary>The place in a top ten (1 to 99); the number stands beside the picture.</summary>
    public int? Rank { get; init; }

    public void Write(ref Html h)
    {
        if (Progress is { } p && (p < 0 || p > 100)) throw new ArgumentOutOfRangeException(nameof(Progress), "A progress is a whole percent from 0 to 100.");
        if (Rank is { } r && (r < 1 || r > 99)) throw new ArgumentOutOfRangeException(nameof(Rank), "A rank is 1 to 99.");
        h.Open(Tag.Div); h.Class("media-card"u8); if (Rank is not null) h.Class("ranked"u8); if (Selecting) h.Class("selecting"u8);
        if (Rank is { } rank) { h.Open(Tag.Span); h.Class("media-rank"u8); h.Set(Attr.AriaHidden, "true"); h.Text(rank.ToString(System.Globalization.CultureInfo.InvariantCulture)); h.Close(Tag.Span); }
        h.Open(Tag.Div); h.Class("media-body"u8);
        WritePicture(ref h);
        h.Open(Tag.H3); h.Class("media-title"u8);
        h.Open(Tag.A); h.Class("media-link"u8); h.Set(Attr.Href, href); h.Text(title); h.Close(Tag.A);
        h.Close(Tag.H3);
        WriteMeta(ref h);
        h.Close(Tag.Div);
        h.Close(Tag.Div);
    }

    private void WritePicture(ref Html h)
    {
        h.Open(Tag.Div); h.Class("media-pic"u8);
        if (Image is not null) { h.Open(Tag.Img); h.Set(Attr.Src, Image); h.Set(Attr.Alt, ""); h.Set(Loading, "lazy"); h.Set(Decoding, "async"); h.Close(Tag.Img); }
        else Icon.Write(ref h, KindIcon, "l");
        if (Overlay is not null || Progress is not null)
        {
            h.Open(Tag.Div); h.Class("media-foot"u8);
            if (Overlay is not null) { h.Open(Tag.Span); h.Class("media-said"u8); Icon.Write(ref h, OverlayIcon); h.Open(Tag.Span); h.Text(Overlay); h.Close(Tag.Span); h.Close(Tag.Span); }
            if (Progress is { } p) new Meter(p, 100) { Bare = true, LabelKey = "media.progress" }.Write(ref h);
            h.Close(Tag.Div);
        }
        if (SelectName is not null)
        {
            h.Open(Tag.Input); h.Class("media-pick"u8); h.Set(Attr.Type, "checkbox"); h.Set(Attr.NameOf, SelectName); h.Set(Attr.Value, Value ?? ""); if (Selected) h.Flag(Attr.Checked);
            h.AttrT(Attr.AriaLabel, "media.select", ("title", title));
        }
        if (Heart is { } heart) WriteHeart(ref h, heart);
        h.Close(Tag.Div);
    }

    private void WriteHeart(ref Html h, MediaHeart heart)
    {
        Form.Begin(ref h, heart.Action, "media-heart");
        foreach (var f in heart.Fields) { h.Open(Tag.Input); h.Set(Attr.Type, "hidden"); h.Set(Attr.NameOf, f.Name); h.Set(Attr.Value, f.Value); }
        h.Open(Tag.Input); h.Set(Attr.Type, "hidden"); h.Set(Attr.NameOf, MediaHeart.Field); h.Set(Attr.Value, heart.On ? "false" : "true");
        h.Open(Tag.Button); ButtonLook.Classes(ref h, ButtonKind.Neutral, iconOnly: true, wide: false); h.Class("sm"u8); h.Set(Attr.Type, "submit");
        var key = heart.On ? "media.unlike" : "media.like";
        h.AttrT(Attr.AriaLabel, key, ("title", title)); h.AttrT(Attr.Title, key, ("title", title)); h.Set(Attr.AriaPressed, heart.On ? "true" : "false");
        Icon.Write(ref h, "heart");
        h.Close(Tag.Button);
        h.Close(Tag.Form);
    }

    private void WriteMeta(ref Html h)
    {
        if (Kind is null && Year is null && MenuItems is null) return;
        h.Open(Tag.Div); h.Class("media-meta"u8);
        h.Open(Tag.Span); h.Class("media-kind"u8);
        if (Kind is not null || Year is not null) Icon.Write(ref h, KindIcon);
        h.Open(Tag.Span); if (Kind is not null) h.Text(Kind); if (Kind is not null && Year is not null) h.Text(" \u00b7 "); if (Year is not null) h.Text(Year); h.Close(Tag.Span);
        h.Close(Tag.Span);
        if (MenuItems is { } items) new Menu("media.menu", items) { AlignStart = false }.Write(ref h);
        h.Close(Tag.Div);
    }
}
