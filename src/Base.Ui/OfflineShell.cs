namespace Base.Ui;

/// <summary>
/// The shell of an offline set (decision 908): the page the worker answers with when there is no network. A static document made from the build, one per language, with no person, no token and no row in it; the script writes the copy of the device into it.
/// It needs only files under the build id, which the worker keeps (SEC-08).
/// </summary>
public static class OfflineShell
{
    /// <returns>The document and the files of the look it names (each a path under <c>/a/&lt;build id&gt;/</c>).</returns>
    public static (byte[] Document, IReadOnlyList<string> Files) Render(Assets assets, TextSet set, string appName, Look look, bool filledIcons, IReadOnlyList<string> sets, string titleKey, IComponent content)
    {
        using var body = new PooledBuffer(4 * 1024);
        using var head = new PooledBuffer(1024);
        var uses = new PageUses();
        var b = new Html(body, set, null, new IconSet(assets.Url("icons.svg"), filledIcons), uses);
        b.Open(Tag.Body);
        b.Open(Tag.Header); b.Class("offline-top"u8); b.Open(Tag.A); b.Set(Attr.Href, "/"); b.Text(appName); b.Close(Tag.A); b.Close(Tag.Header);
        b.Open(Tag.Main); b.Class("page"u8); b.Class("narrow"u8);
        b.Open(Tag.H1); b.Class("page-title"u8); b.T(titleKey); b.Close(Tag.H1);
        content.Write(ref b);
        b.Close(Tag.Main);
        new OfflineMount(null, sets).Write(ref b);
        b.Close(Tag.Body);
        b.Close(Tag.Html);
        PageDocument.WriteHead(new Html(head, set), titleKey, null, appName, set, null, assets, uses, look: look);
        var document = new byte[head.WrittenCount + body.WrittenCount];
        head.WrittenSpan.CopyTo(document);
        body.WrittenSpan.CopyTo(document.AsSpan(head.WrittenCount));
        // what the head names besides the parts: the look, the icons, the face of the look and the app's own stylesheet, and the module the two scripts import
        var files = new List<string> { "tokens.css", "kit.css", "icons.svg", "c/offline-core.js", PageDocument.FontFile(look.Font), "app.css" };
        files.AddRange(uses.Files);
        return (document, files.Where(assets.Has).Distinct(StringComparer.Ordinal).ToList());
    }
}
