using Base.Service;
using Microsoft.AspNetCore.Http;

namespace Base.Ui;

/// <summary>The parts of an HTML document that every answer of the base shares: the head with the files of the look, the language and the person's light or dark.</summary>
internal static class PageDocument
{
    /// <summary>The always loaded files of the look, in this order: the tokens, the classes of 0.x, the few rules the server's markup needs, and the app's own stylesheet when it has one (COLOR-01: one variable in it).</summary>
    private static readonly string[] Always = ["tokens.css", "base.css", "pages.css"];

    /// <summary>
    /// The person's colour as the file name of a stylesheet: six hex digits in lower case, or null (no colour of their own, or a value that is none). Only these six characters ever reach the address.
    /// </summary>
    public static string? AccentFile(string? accent)
    {
        if (accent is not { Length: 7 } || accent[0] != '#') return null;
        foreach (var c in accent.AsSpan(1)) if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f'))) return null;
        return accent[1..];
    }

    /// <summary>Whether the client asks for a page: a browser's <c>Accept</c> names <c>text/html</c>. A script or a tool that does not keeps the short plain text.</summary>
    public static bool AcceptsHtml(HttpRequest request) => request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);

    public static void WriteHead(Html h, string? titleKey, string? titleText, string? appName, TextSet set, Caller? caller, Assets assets, PageUses uses)
    {
        h.Raw("<!doctype html>"u8);
        h.Open(Tag.Html); h.Set(Attr.Lang, set.Language);
        // the person's choice sits on the root element from the first byte, so the page never flashes the wrong light or dark (the 0.x scheme attribute of tokens.css)
        if (caller is { Theme: "light" or "dark" } themed) h.Set(Attr.DataScheme, themed.Theme);
        h.Open(Tag.Head);
        h.Open(Tag.Meta); h.Set(Attr.Charset, "utf-8");
        h.Open(Tag.Meta); h.Set(Attr.NameOf, "viewport"); h.Set(Attr.Content, "width=device-width, initial-scale=1");
        h.Open(Tag.Title);
        if (titleKey is not null) h.T(titleKey); else if (titleText is not null) h.Text(titleText);
        if (appName is not null) { if (titleKey is not null || titleText is not null) h.Text(" · "); h.Text(appName); }
        h.Close(Tag.Title);
        foreach (var file in Always) Style(ref h, assets, file);
        // a part that names a file the build does not have is a mistake of the code: it stops here, not in the browser as a 404
        foreach (var file in uses.Files) if (!assets.Has(file)) throw new InvalidOperationException($"A part of the page uses the file '{file}', which is not in the build.");
        // the order of the cascade: the base's files, the files of the parts the page used, the app's stylesheet, then the files of the page itself (a later one may refine an earlier one)
        foreach (var file in uses.Files) if (IsStyle(file) && !IsPageFile(file)) Style(ref h, assets, file);
        if (assets.Has("app.css")) Style(ref h, assets, "app.css");
        foreach (var file in uses.Files) if (IsStyle(file) && IsPageFile(file)) Style(ref h, assets, file);
        if (AccentFile(caller?.Accent) is { } accent)
        {
            h.Open(Tag.Link); h.Set(Attr.Rel, "stylesheet"); h.Set(Attr.Href, "/accent/" + accent + ".css");
        }
        // the modules last: a module is deferred by the browser anyway, and a page that used no scripted part links none (CODE-06, PAGE-01)
        foreach (var file in uses.Files)
            if (file.EndsWith(".js", StringComparison.Ordinal))
            {
                h.Open(Tag.Script); h.Set(Attr.Type, "module"); h.Set(Attr.Src, assets.Url(file)); h.Close(Tag.Script);
            }
        h.Close(Tag.Head);
    }

    private static bool IsStyle(string file) => file.EndsWith(".css", StringComparison.Ordinal);

    /// <summary>The file of a page of the app (<c>p/ItemsPage.css</c>): it comes after the app's own stylesheet.</summary>
    private static bool IsPageFile(string file) => file.StartsWith("p/", StringComparison.Ordinal);

    private static void Style(ref Html h, Assets assets, string file)
    {
        h.Open(Tag.Link); h.Set(Attr.Rel, "stylesheet"); h.Set(Attr.Href, assets.Url(file));
    }
}
