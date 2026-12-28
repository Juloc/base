using System.Text.RegularExpressions;
using Base.Ui;
using Microsoft.AspNetCore.Http;

namespace Base.Tests;

/// <summary>
/// The guard of the CSS per part (decision 862). A part marked as moved has all its rules in its own file (<c>Components/&lt;Name&gt;/&lt;Name&gt;.css</c>, served as <c>c/&lt;Name&gt;.css</c>, in the layer <c>parts</c>) and none in the legacy pieces;
/// a part file is linked only by a page that shows the part, so a component must name it; the CSS every page links stays under a budget; a part that arrives later brings its stylesheets in its answer.
/// </summary>
public class CssPartsTests
{
    /// <summary>The parts whose rules are all in their own file, each with the selectors that belong to it. A rule of Styles/ that matches is a rule left behind. Add a part here when it is moved.</summary>
    private static readonly (string File, Regex Selectors)[] Moved =
    [
        ("Components/Dock/Dock.css", new(@"\.pill(?![-a-z])|\.shell-tabs|\.tabs-scroll|\.tab(?![-a-z])|\.tab-pill|\.pillbox", RegexOptions.Compiled)),
        ("Components/TopBar/TopBar.css", new(@"\.shell-head|\.shell-title|\.head-brand|\.top-bar\b", RegexOptions.Compiled)),
    ];

    /// <summary>The selector lists (the text before each <c>{</c>) of a stylesheet, comments out, the contents of @media and @supports included.</summary>
    internal static IEnumerable<string> Selectors(string css)
    {
        css = Regex.Replace(css, @"/\*.*?\*/", "", RegexOptions.Singleline);
        var start = 0;
        for (var i = 0; i < css.Length; i++)
        {
            var c = css[i];
            if (c == '"' || c == '\'') { var q = c; i++; while (i < css.Length && css[i] != q) { if (css[i] == '\\') i++; i++; } continue; }
            if (c == '{') { var sel = css[start..i].Trim(); if (sel.Length > 0 && !sel.StartsWith('@')) yield return sel; start = i + 1; }
            else if (c is '}' or ';') start = i + 1;
        }
    }

    [Fact]
    public void A_moved_part_has_no_rule_left_in_the_legacy_pieces_and_a_file_of_its_own()
    {
        var legacy = Directory.EnumerateFiles(Repo.Path_("src", "Base.Ui", "Styles"), "*.css").ToList();
        Assert.NotEmpty(legacy);
        var left = new List<string>();
        foreach (var (file, selectors) in Moved)
        {
            Assert.True(File.Exists(Repo.Path_("src", "Base.Ui", file)), file + " is missing");
            Assert.DoesNotContain(file, KitCss.ReadParts(Repo.Read("src", "Base.Ui", "Styles", "kit.parts")));         // a moved part is served on its own, not inside kit.css
            foreach (var f in legacy)
                foreach (var sel in Selectors(File.ReadAllText(f)).Where(s => selectors.IsMatch(s)))
                    left.Add($"{Path.GetFileName(f)}: {sel[..Math.Min(sel.Length, 100)]}  (belongs to {file})");
            // and it is written in its file: at least one rule there
            Assert.Contains(Selectors(Repo.Read("src", "Base.Ui", file)), s => selectors.IsMatch(s));
        }
        Assert.True(left.Count == 0, "rules of a moved part are still in the legacy files (move them into the part's file):\n" + string.Join("\n", left));
    }

    [Fact]
    public void A_part_file_that_kit_parts_does_not_list_is_named_by_a_component()
    {
        var listed = KitCss.ReadParts(Repo.Read("src", "Base.Ui", "Styles", "kit.parts"));
        var code = string.Concat(RuleFileTests.Files(["src", "samples"], "*.cs").Select(File.ReadAllText));
        var own = Directory.EnumerateFiles(Repo.Path_("src", "Base.Ui", "Components"), "*.css", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Repo.Path_("src", "Base.Ui"), f).Replace('\\', '/')).Where(f => !listed.Contains(f)).ToList();
        Assert.NotEmpty(own);
        foreach (var f in own)
            Assert.True(code.Contains($"\"c/{Path.GetFileName(f)}\"", StringComparison.Ordinal), $"{f} is a part file of its own, so a component must name it: h.Use(\"c/{Path.GetFileName(f)}\") where the part writes itself, or Files = [..] on its catalogue example");
    }

    [Fact]
    public void Part_files_are_served_in_the_layer_parts_and_the_legacy_text_in_the_layer_legacy()
    {
        var assets = new Assets([typeof(Page).Assembly], new Dictionary<string, byte[]>());
        Assert.True(assets.Has("c/Dock.css") && assets.Has("c/TopBar.css"));
        var files = KitCss.Files(KitCss.Sources([typeof(Page).Assembly]));
        foreach (var (file, _) in Moved) Assert.StartsWith("@layer parts {\n", System.Text.Encoding.UTF8.GetString(files["c/" + Path.GetFileName(file)]));
        foreach (var (file, layer) in KitCss.CoreParts) Assert.StartsWith("@layer " + layer + " {\n", System.Text.Encoding.UTF8.GetString(files[file]));      // the one-look parts: each its own sublayer of parts, the button the lowest      // the base look of the others: the lowest sublayer of parts, above the legacy text, below every other part file
        Assert.StartsWith(KitCss.Header + "@layer legacy {\n", System.Text.Encoding.UTF8.GetString(files["kit.css"]));
    }

    /// <summary>
    /// What every page links, in bytes of text before packing (measured on 21 Dec 2026 after the dock and the top bar moved out of kit.css: tokens.css 42 KB plus kit.css 490 KB = 532 KB (536 000 characters), plus the dock and the top bar 21 KB = 552 KB; before the move kit.css was 516 KB, a page 558 KB, 115 KB packed). The budget only falls:
    /// a part that moves out of kit.css makes it smaller, and a page then links only the parts it shows.
    /// Raised once for the bar at the bottom of the frame (decision 880, FrameBar.css and its rule in Dock.css, 2.5 KB; only an app that asks for the bar links FrameBar.css).
    /// Raised by 100 bytes for the icon set "Relief" (decision 925): <c>.icon .d</c> needs <c>fill-rule: evenodd</c> for its areas, 39 bytes over dev's 610 KB.
    /// </summary>
    private const int CoreBudgetBytes = 390_000;
    private const int PageBudgetBytes = 465_000;     // measured as the browser gets it, without comments, since decision 1082 (625 000 with them; 610 100 until 24 Dec, the coordinator: a budget holds nothing up) what every page of the shell links: tokens.css, kit.css, the core parts and the frame's own files (600 KB on 22 Dec, 608 KB with the chart scale, the file dialog and the mail parts of the same day); before, the files of single pages were counted too, so every new part broke it
    private const int PartBudgetBytes = 50_000;      // one file that only the pages showing the part link (the biggest is DeskFrame.css with 48 KB)
    private static readonly string[] FrameParts = ["Dock.css", "TopBar.css", "Profile.css"];

    [Fact]
    public void The_css_every_page_links_stays_under_its_budget()
    {
        // what the browser gets, so without the comments (decision 1082)
        var core = LeanFiles.Style(Repo.KitCss()).Length + LeanFiles.Style(Repo.Read("src", "Base.Ui", "Kit", "tokens.css")).Length;
        Assert.True(core <= CoreBudgetBytes, $"tokens.css and kit.css are {core} bytes, the budget is {CoreBudgetBytes}: move a part out of kit.css instead of adding to it");
        var listed = KitCss.ReadParts(Repo.Read("src", "Base.Ui", "Styles", "kit.parts"));
        var ui = Repo.Path_("src", "Base.Ui");
        var own = Directory.EnumerateFiles(Path.Combine(ui, "Components"), "*.css", SearchOption.AllDirectories)
            .Where(f => !listed.Contains(Path.GetRelativePath(ui, f).Replace('\\', '/'))).ToDictionary(f => Path.GetFileName(f), f => LeanFiles.Style(File.ReadAllText(f)).Length);        // every part file served on its own
        var always = KitCss.CoreParts.Select(c => c.File["c/".Length..]).Concat(FrameParts).ToHashSet();
        Assert.Subset(own.Keys.ToHashSet(), always);
        var page = core + own.Where(p => always.Contains(p.Key)).Sum(p => p.Value);
        Assert.True(page <= PageBudgetBytes, $"every page links {page} bytes of CSS, the budget is {PageBudgetBytes}");
        foreach (var (file, bytes) in own.Where(p => !always.Contains(p.Key))) Assert.True(bytes <= PartBudgetBytes, $"{file} has {bytes} bytes, the budget of a part's own file is {PartBudgetBytes}");
    }

    [Fact]
    public void An_answer_names_the_stylesheets_of_its_parts_so_a_script_can_wait_for_them()
    {
        var assets = new Assets([typeof(Page).Assembly], new Dictionary<string, byte[]>());
        var uses = new PageUses();
        uses.Add("c/Dock.css"); uses.Add("c/Dock.js"); uses.Add("c/TopBar.css");
        var response = new DefaultHttpContext().Response;
        PageDocument.WriteStylesHeader(response, assets, uses);
        Assert.Equal($"{assets.Url("c/Dock.css")},{assets.Url("c/TopBar.css")}", response.Headers[PageDocument.StylesHeader].ToString());       // styles only, no script, in the order of use
        Assert.Equal(assets.Url("c/Dock.js"), response.Headers[PageDocument.ScriptsHeader].ToString());          // the modules apart, so a part the page did not hold starts when it arrives
        var none = new DefaultHttpContext().Response;
        PageDocument.WriteStylesHeader(none, assets, new PageUses());
        Assert.False(none.Headers.ContainsKey(PageDocument.StylesHeader));
    }

    [Fact]
    public void Every_script_that_shows_a_fetched_part_waits_for_its_stylesheets()
    {
        // each module that fetches html and puts it into the page calls styled(answer) on the answer first (dom.js reads the header and waits)
        foreach (var file in new[] { "Chart/Chart.js", "DayList/DayList.js", "DeskSearch/Search.js", "DialogHost/DialogHost.js", "Launcher/Home.js", "LiveRegion/LiveRegion.js", "Notify/Notify.js", "Pager/Pager.js", "Swap/Swap.js", "Table/Table.js" })
        {
            var text = Repo.Read("src", "Base.Ui", "Components", file);
            Assert.Matches(@"await styled\(", text);
        }
        Assert.Contains("X-Base-Styles", Repo.Read("src", "Base.Ui", "Components", "Script", "dom.js"));
        Assert.Contains("X-Base-Scripts", Repo.Read("src", "Base.Ui", "Components", "Script", "dom.js"));
        Assert.Contains("closest('b-swap')", Repo.Read("src", "Base.Ui", "Components", "AutoSave", "AutoSave.js"));          // a form that saves at once and swaps parts is sent by a submit
    }
}
