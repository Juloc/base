using Base.Service;

namespace Base.Ui;

/// <summary>
/// One picture of a <see cref="PageStrip"/>. <paramref name="Caption"/> is the plain text under it (<c>Photo 1</c>, a file name); <paramref name="Src"/> its picture, null for a file that has none (a file symbol stands there);
/// <paramref name="Href"/> where a tap on the picture leads. All addresses are paths of this server.
/// </summary>
public sealed record StripPage(string Caption, string? Src = null, string? Href = null)
{
    /// <summary>The page that moves the picture one place forward (a post); null: no key (the first one).</summary>
    public string? ForwardAction { get; init; }

    /// <summary>The page that takes the picture out (a post); null: no key.</summary>
    public string? RemoveAction { get; init; }

    /// <summary>Hidden fields both posts carry: which picture.</summary>
    public (string Name, string Value)[] Fields { get; init; } = [];
}

/// <summary>
/// The pictures of one paper in their order, large enough to read what they show (decision 955): the photos of a long receipt, the scans of a letter, before they are read. Each has its caption and, under it, the keys "forward"
/// and "take out" (small post forms, so it works without script); <see cref="Add"/> is the last tile, usually a <see cref="FileDrop"/> with <c>Tile = true</c> ("One more photo"). A picture is shown whole, never cut. Not for a
/// collection to browse (<see cref="Gallery"/>) and not for reading a document (<see cref="DocView"/>).
/// </summary>
public sealed class PageStrip(string labelKey, IReadOnlyList<StripPage> pages) : IComponent
{
    /// <summary>The most pictures one strip shows; more is an <see cref="ArgumentException"/>.</summary>
    public const int MaxPages = 60;

    private static readonly Attr Decoding = Attr.Of("decoding");

    /// <summary>The last tile: the way to add one.</summary>
    public IComponent? Add { get; init; }

    public void Write(ref Html h)
    {
        if (pages.Count > MaxPages) throw new ArgumentException($"A strip shows at most {MaxPages} pictures.", nameof(pages));
        h.Use("c/PageStrip.css");
        h.Open(Tag.Ol); h.Class("pstrip"u8); h.AttrT(Attr.AriaLabel, labelKey);
        foreach (var page in pages)
        {
            if (page.Src is not null && !RequestChecks.IsOwnImagePath(page.Src)) throw new ArgumentException("A picture of a strip is a path of this server (KIT-04).", nameof(pages));
            if (page.Href is not null && !RequestChecks.IsLocalPath(page.Href)) throw new ArgumentException("The link of a strip's picture is a path of this server.", nameof(pages));
            h.Open(Tag.Li); h.Class("ps-page"u8);
            var frame = page.Href is null ? Tag.Div : Tag.A;
            h.Open(frame); h.Class("ps-sheet"u8);
            if (page.Href is not null) { h.Set(Attr.Href, page.Href); h.Set(Attr.AriaLabel, page.Caption); }
            if (page.Src is not null) { h.Open(Tag.Img); h.Set(Attr.Src, page.Src); h.Set(Attr.Alt, ""); h.Set(Decoding, "async"); h.Close(Tag.Img); }
            else Icon.Write(ref h, "file");
            h.Close(frame);
            h.Open(Tag.Div); h.Class("ps-foot"u8);
            h.Open(Tag.Span); h.Class("ps-name"u8); h.Text(page.Caption); h.Close(Tag.Span);
            if (page.ForwardAction is not null) new PostButton(page.ForwardAction, "strip.forward") { IconName = Ic.Left, IconOnly = true, Fields = page.Fields }.Write(ref h);
            if (page.RemoveAction is not null) new PostButton(page.RemoveAction, "strip.remove") { IconName = Ic.Trash, IconOnly = true, Fields = page.Fields }.Write(ref h);
            h.Close(Tag.Div);
            h.Close(Tag.Li);
        }
        if (Add is not null) { h.Open(Tag.Li); h.Class("ps-add"u8); Add.Write(ref h); h.Close(Tag.Li); }
        h.Close(Tag.Ol);
    }
}
