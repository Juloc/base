namespace Base.Ui;

/// <summary>The state of an episode for the person: not seen yet, seen, or missing (not in the library).</summary>
public enum EpisodeState { New, Seen, Missing }

/// <summary>The picture at the start of a media row: the still (16:9) or the poster (2:3) as a raised plate of <see cref="MediaCard"/> (class <c>media-pic</c>), or the quiet tile with the kind's icon. Decoration: the title stands next to it.</summary>
internal sealed class MediaStill(string? image, bool backdrop, string icon) : IComponent
{
    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("media-pic"u8); if (backdrop) h.Class("backdrop"u8); h.Set(Attr.AriaHidden, "true");
        if (image is not null) { h.Open(Tag.Img); h.Set(Attr.Src, image); h.Set(Attr.Alt, ""); h.Set(Attr.Of("loading"), "lazy"); h.Set(Attr.Of("decoding"), "async"); h.Close(Tag.Img); }
        else Icon.Write(ref h, icon, "l");
        h.Close(Tag.Div);
    }
}

/// <summary>
/// One episode as a line of a <see cref="RowList"/>: the kit's <see cref="ListRow"/> with the still as its lead, "S1 · F7 · title" as its name, the facts (length, air date: words of the page) as its second line, the state as a <see cref="Badge"/>
/// at the end and the progress as the kit's <see cref="Meter"/> under the facts. With <see cref="PlayHref"/> the whole row is the one link (it plays, or resumes at <see cref="ResumeAt"/>, which shows as words under the facts); without it
/// (a missing episode) the row is no link. Words of the data are written escaped.
/// </summary>
/// <param name="label">The number as the page writes it ("S1 · F7").</param>
/// <param name="title">The episode's title.</param>
public sealed class EpisodeCard(string label, string title) : IComponent
{
    public string? Image { get; init; }

    /// <summary>The line under the title ("42 min · 12 Dec 2026").</summary>
    public string? Facts { get; init; }
    public EpisodeState State { get; init; } = EpisodeState.New;

    /// <summary>Whole percent 0 to 100 of the bar under the facts; null for none (a bar is only for an episode that was started).</summary>
    public int? Progress { get; init; }

    /// <summary>Where the row leads: the player. Null for a row that leads nowhere.</summary>
    public string? PlayHref { get; init; }

    /// <summary>The place to resume at ("12:30"); the row then says "Resume 12:30", else "Play" when there is a <see cref="PlayHref"/>.</summary>
    public string? ResumeAt { get; init; }

    public void Write(ref Html h)
    {
        if (Progress is { } p && (p < 0 || p > 100)) throw new ArgumentOutOfRangeException(nameof(Progress), "A progress is a whole percent from 0 to 100.");
        var state = State switch { EpisodeState.Seen => Badge.Ok("media.episode.seen"), EpisodeState.Missing => Badge.Gone("media.episode.missing"), _ => Badge.Info("media.episode.new") };
        new ListRow(new MediaStill(Image, true, Ic.Video), new Text(label + " \u00b7 " + title), Facts is null ? null : new Text(Facts), state)
        {
            Href = PlayHref,
            Extra = [.. Progress is { } v ? new IComponent[] { new Meter(v, 100) { Bare = true, LabelKey = "media.progress" } } : [], new PlayWords(PlayHref is not null, ResumeAt)],
        }.Write(ref h);
    }
}

/// <summary>"Play" or "Resume 12:30" with the play icon, in the quiet words of a media card's kind line (the classes of <see cref="MediaCard"/>); nothing when the row leads nowhere.</summary>
internal sealed class PlayWords(bool on, string? at) : IComponent
{
    public void Write(ref Html h)
    {
        if (!on) return;
        h.Open(Tag.Span); h.Class("media-meta"u8); h.Open(Tag.Span); h.Class("media-kind"u8);
        Icon.Write(ref h, "play");
        h.Open(Tag.Span); if (at is null) h.T("media.play"); else h.T("media.resume", ("at", at)); h.Close(Tag.Span);
        h.Close(Tag.Span); h.Close(Tag.Span);
    }
}

/// <summary>
/// The way back to what a person was in the middle of (a book, a series) as a line of a <see cref="RowList"/>: the kit's <see cref="ListRow"/> with the poster as its lead, the title, the unit ("Band 16", "S3 F1") as its second line,
/// the progress as the kit's <see cref="Meter"/>, the one link "Continue" under them (the row itself is no link, so the small menu beside it is a separate control) and the kit's <see cref="Menu"/> ("Mark as read", "Remove from the row").
/// </summary>
public sealed class ContinueReading(string title, string href) : IComponent
{
    public string? Image { get; init; }
    public string KindIcon { get; init; } = Ic.Book;

    /// <summary>Where the person is: "Band 16", "S3 F1".</summary>
    public string? Unit { get; init; }

    /// <summary>Whole percent 0 to 100; null for no bar.</summary>
    public int? Progress { get; init; }

    /// <summary>The lines of the small menu; null for none.</summary>
    public MenuItem[]? MenuItems { get; init; }

    public void Write(ref Html h)
    {
        if (Progress is { } p && (p < 0 || p > 100)) throw new ArgumentOutOfRangeException(nameof(Progress), "A progress is a whole percent from 0 to 100.");
        var go = new LinkButton(href, "media.continue", true) { IconName = "play", Mini = true };
        IComponent[] end = MenuItems is { } items ? [new Menu("media.menu", items)] : [];
        new ListRow(new MediaStill(Image, false, KindIcon), new Text(title), Unit is null ? null : new Text(Unit), end)
        {
            Extra = [.. Progress is { } v ? new IComponent[] { new Meter(v, 100) { Bare = true, LabelKey = "media.progress" } } : [], go],
        }.Write(ref h);
    }
}
