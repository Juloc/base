using System.Text;
using System.Text.RegularExpressions;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>
/// The Kit (src/Base.Ui/Kit/, decision 355): CSS, one font and one optional script, nothing from the server. <c>Kit/demo.html</c> is a static copy of the catalogue's markup: each of its sections (<c>data-example</c>) holds
/// exactly what <c>/base/catalog</c> renders for that example (the catalogue renders through the components, so a component renders what the demo shows). The test compares them; with
/// <c>KIT_DEMO_WRITE=1</c> it writes the demo again from the catalogue instead.
/// </summary>
public class KitDemoTests
{
    // the examples of the demo, in order: the main parts of the look
    private static readonly string[] Examples = ["buttons", "chips", "notices-and-badges", "state-tag", "choices", "form-with-fields", "period-stepper", "list-with-an-add-row-and-a-delete-row", "values-box-and-number-trio", "progress-and-numbers", "number-boxes", "bar-chart--donut-and-line-chart", "pill", "side-menu", "result-card", "dialog-page", "card", "ring--meter-and-spark", "empty-state", "capsule-and-tabs",
        "rows-with-meters--links-and-tags", "values-box-and-quiet-line", "result-box", "hero-card-with-a-number-trio", "filter-chips-with-counts", "words-of-time", "small-bars", "title--back-link-and-big-head", "two-fields--password-eye-and-a-wide-button", "meter-with-a-threshold-mark", "state-chip--countdown--late-text-and-tint-dot", "weekday-chips", "icons-of-the-machine-and-the-day",
        "toast-with-undo", "date--month-and-time-fields--and-a-choice-of-three", "apply-steps-with-states", "time-rail", "week-grid-and-weekday-strip", "week-square-year-grid", "file-rows-and-file-tiles", "log", "terminal-and-remote-desktop-screens", "country-list",
        "card-variants", "dense-list", "grouped-list", "list-as-tiles", "table-with-tinted-rows", "workspace--first-state", "app-grid-with-a-folder", "desktop-shell--dock--window--launcher", "context-menu", "search-results-and-sources"];

    // the head of the demo: the kit by relative path, nothing else. Light and dark follow the device (prefers-color-scheme); <html data-scheme="dark"> would force one; the colour is --accent-color on :root
    private const string Head = """
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Base Kit demo</title>
        <link rel="stylesheet" href="tokens.css">
        <link rel="stylesheet" href="kit.css">
        </head>
        <body>
        <main class="els">

        """;

    private static string Normalise(string html)
    {
        html = Regex.Replace(html, @"/a/[0-9a-f]{16}/icons\.svg#|/a/test/icons\.svg#", "#");        // the sprite is inline in the demo: an external <use> does not work from a file
        html = Regex.Replace(html, @"data-icons=""/a/(?:[0-9a-f]{16}|test)/icons\.svg""", "data-icons=\"\"");        // a part that draws its icons by script (dom.js: data-icons + "#name") uses the inline sprite too; the demo holds no build id, so a CSS change does not make it stale
        html = html.Replace("src=\"/icon.svg\"", "src=\"data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 8 8'%3E%3Crect width='8' height='8' fill='%23888'/%3E%3C/svg%3E\"");     // the app icon is an image of the server; the demo has no server, so a plain square stands in
        html = Regex.Replace(html, @"(name=""_token""[^>]*value="")[^""]*", "$1demo");
        html = Regex.Replace(html, @"(value="")[^""]{20,}(""[^>]*name=""_token"")", "$1demo$2");
        return html;
    }

    private static Dictionary<string, string> Demos(string page)
    {
        var found = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(page, @"<section class=""cat-item"" id=""c-([a-z0-9-]+)"">.*?<div class=""cat-demo"">(.*?)</div><pre class=""cat-code"">", RegexOptions.Singleline))
            found[m.Groups[1].Value] = Normalise(m.Groups[2].Value);
        return found;
    }

    // the title of each example as the catalogue writes it (with its commas): the label of the section in the demo
    private static Dictionary<string, string> Titles(string page)
    {
        var found = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(page, @"<section class=""cat-item"" id=""c-([a-z0-9-]+)""><h3 class=""cat-title"">(?:<a [^>]*>)?(.*?)(?:</a>)?</h3>", RegexOptions.Singleline))
            found[m.Groups[1].Value] = m.Groups[2].Value;
        return found;
    }

    [Fact]
    public async Task The_demo_page_holds_the_markup_of_the_catalogue_and_needs_nothing_of_the_server()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var viewer = await kit.AddPersonAsync("Test Viewer", "viewer", "en");
        // the catalogue is one page per group (decision 816); the demo holds them all, so it reads every group page
        var catalogue = "";
        foreach (var group in Catalogue.Groups)
            catalogue += await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/base/catalog?group=" + Catalogue.GroupSlug(group), viewer.Token)));
        var demos = Demos(catalogue);
        var titles = Titles(catalogue);
        foreach (var id in Examples) Assert.True(demos.ContainsKey(id), "the catalogue has no example '" + id + "'");

        var path = Repo.Path_("src", "Base.Ui", "Kit", "demo.html");
        var page = new StringBuilder();
        page.Append(Head);
        // the icon sprite inline (Kit/icons.svg): a page opened as a file cannot use an external svg, a server's page links it
        var sprite = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Kit", "icons.svg"));
        var inner = sprite[(sprite.IndexOf('>', sprite.IndexOf("<svg", StringComparison.Ordinal)) + 1)..sprite.LastIndexOf("</svg>", StringComparison.Ordinal)];
        page.Append("<svg class=\"sprite\" width=\"0\" height=\"0\" aria-hidden=\"true\" focusable=\"false\">").Append(inner.Trim()).Append("</svg>\n");
        foreach (var id in Examples)
            page.Append($"<section class=\"el\" data-example=\"{id}\">\n<p class=\"plabel\">{titles[id]}</p>\n{demos[id]}\n</section>\n");
        page.Append("</main>\n");
        // the reference parts: the markup of the Family Design page copied one to one (decision 356), after the examples of the catalogue
        var reference = File.ReadAllText(Repo.Path_("tests", "Base.Tests", "TestData", "kit-reference-parts.html"));
        page.Append(reference);
        page.Append("<script src=\"kit.js\"></script>\n</body>\n</html>\n");
        if (Environment.GetEnvironmentVariable("KIT_DEMO_WRITE") == "1") File.WriteAllText(path, page.ToString());
        var written = File.ReadAllText(path); var made = page.ToString();
        var at = 0; while (at < written.Length && at < made.Length && written[at] == made[at]) at++;      // where they part, so a red run says what moved
        Assert.True(written == made, $"Kit/demo.html is out of date: run the test with KIT_DEMO_WRITE=1 to write it again from the catalogue (first difference at {at}: file \"{Near(written, at)}\" vs catalogue \"{Near(made, at)}\")");

        // the demo links the kit by relative path and nothing else; no server address, no inline style
        var html = File.ReadAllText(path);
        Assert.Contains("href=\"tokens.css\"", html);
        Assert.Contains("href=\"kit.css\"", html);
        Assert.DoesNotMatch(@"<(link|script|img)[^>]*(href|src)=""(/|https?:)", html);
        Assert.DoesNotContain("style=\"", html[..html.IndexOf("<!-- Reference parts", StringComparison.Ordinal)]);      // the examples write no inline style; the reference parts keep the few the reference has
    }

    [Fact]
    public void The_kit_folder_holds_css_font_and_two_scripts_and_carries_the_version_of_the_base()
    {
        var dir = Repo.Path_("src", "Base.Ui", "Kit");
        // the flag files are checked by FlagTests, their licence text stands here
        var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/')).Where(f => !(f.StartsWith("flags/", StringComparison.Ordinal) && f.EndsWith(".svg", StringComparison.Ordinal))).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["VERSION", "demo.html", "dock.js", "flags/LICENSE-flag-icons.txt", "fonts/IBMPlexSans-OFL.txt", "fonts/IBMPlexSansVariable.woff2", "fonts/InterTight-OFL.txt", "fonts/InterTightVariable.woff2", "fonts/Manrope-OFL.txt", "fonts/ManropeVariable.woff2", "icons.svg", "kit.css", "kit.js", "tokens.css"], files);
        Assert.Equal(File.ReadAllText(Repo.Path_("VERSION")).Trim(), File.ReadAllText(Path.Combine(dir, "VERSION")).Trim());
        Assert.Contains("system-ui, -apple-system, \"Segoe UI\", Roboto, sans-serif", File.ReadAllText(Path.Combine(dir, "tokens.css")));
        // no dependency: the script imports nothing and the styles import nothing
        Assert.DoesNotContain("import ", File.ReadAllText(Path.Combine(dir, "kit.js")));
        Assert.DoesNotContain("import ", File.ReadAllText(Path.Combine(dir, "dock.js")));       // the helper of the desk's dock (decision 475) is as plain
        Assert.DoesNotContain("@import", File.ReadAllText(Path.Combine(dir, "kit.css")));
    }

    private static string Near(string text, int at) => at >= text.Length ? "(end)" : text.Substring(Math.Max(0, at - 60), Math.Min(text.Length - Math.Max(0, at - 60), 160)).ReplaceLineEndings("\\n");
}
