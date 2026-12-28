using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The actions of a row (decision 1071): the server writes keys and one "⋯", and at every width of the row each action stands in one of the two only.</summary>
public class RowKeysTests
{
    private static string Render(RowKeys keys)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(("t.open", "Open"), ("t.on", "Switch it on at the other place"), ("t.edit", "Edit"), ("t.del", "Delete"), ("table.row_menu", "More")), "TOK");
        keys.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static MenuItem A(string key, bool danger = false) => MenuItem.Link(key, "/" + key, Ic.Edit, danger);

    private static int[] Numbers(string html, string start) => [.. Regex.Matches(html, start + "(\\d+)").Select(m => int.Parse(m.Groups[1].Value))];

    [Fact]
    public void One_action_is_a_key_and_has_no_menu()
    {
        var html = Render(new RowKeys("Row", A("t.del", danger: true)));
        Assert.Contains("href=\"/t.del\"", html);
        Assert.DoesNotContain("<details", html);
    }

    [Fact]
    public void Each_further_action_is_a_key_from_the_width_where_its_line_leaves_the_menu()
    {
        var html = Render(new RowKeys("Row", A("t.open"), A("t.on"), A("t.edit")));
        var keys = Numbers(html, "class=\"rks-k rks-k");
        var lines = Numbers(html, "class=\"rks-at rks-m");
        Assert.Equal(keys, lines);
        Assert.Equal(2, keys.Length);
        Assert.True(keys[1] >= keys[0]);      // never a later key before an earlier one
        Assert.Equal([keys[1]], Numbers(html, "class=\"rks-more row-more rks-m"));      // all fit there: no "⋯"
        Assert.Contains(">Row</div>", html);                                          // the sheet of a phone says whose it is
    }

    [Fact]
    public void Longer_words_need_a_wider_row()
    {
        var shorter = Numbers(Render(new RowKeys("Row", A("t.open"), A("t.edit"))), "class=\"rks-k rks-k");
        var longer = Numbers(Render(new RowKeys("Row", A("t.open"), A("t.on"))), "class=\"rks-k rks-k");
        Assert.True(longer[0] > shorter[0]);
    }

    [Fact]
    public void A_dangerous_action_stays_in_the_menu_beside_more_than_one_other()
    {
        var html = Render(new RowKeys("Row", A("t.open"), A("t.edit"), A("t.del", danger: true)));
        Assert.Single(Numbers(html, "class=\"rks-k rks-k"));
        Assert.DoesNotContain("rks-more row-more rks-m", html);                       // the "⋯" stays at every width
        Assert.Single(Regex.Matches(html, "href=\"/t.del\""));
    }

    [Fact]
    public void A_dangerous_action_beside_one_other_becomes_a_key_unless_the_page_says_no()
    {
        Assert.Single(Numbers(Render(new RowKeys("Row", A("t.open"), A("t.del", danger: true))), "class=\"rks-k rks-k"));
        Assert.Empty(Numbers(Render(new RowKeys("Row", A("t.open"), A("t.del", danger: true)) { DangerInMenu = true }), "class=\"rks-k rks-k"));
    }

    [Fact]
    public void A_post_is_a_form_with_its_fields_and_token()
    {
        var html = Render(new RowKeys("Row", MenuItem.Post("t.on", "/do", Ic.Key, fields: ("id", "7"))));
        Assert.Contains("action=\"/do\"", html);
        Assert.Contains("value=\"7\"", html);
        Assert.Contains("TOK", html);
    }

    [Fact]
    public void The_stylesheet_has_a_rule_for_every_step_the_server_writes()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "KitParts", "RowFit.css");
        var html = Render(new RowKeys("Row", A("t.open"), A("t.on"), A("t.on"), A("t.on"), A("t.on"), A("t.on")));
        foreach (var step in Numbers(html, "class=\"rks-k rks-k")) Assert.Contains($".rks > .rks-k{step} {{ display: contents; }} .rks .rks-m{step} {{ display: none; }}", css);
    }

    [Fact]
    public async Task The_place_of_an_open_list_at_the_edges_of_the_window()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-menu-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Script", "menu-at.js"), Path.Combine(dir.FullName, "menu-at.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "menu-spot.test.mjs"), Path.Combine(dir.FullName, "menu-spot.test.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "menu-pointer.test.mjs"), Path.Combine(dir.FullName, "menu-pointer.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "menu-spot.test.mjs", "menu-pointer.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, output);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task Escape_and_a_press_beside_the_sheet_close_the_menu_only()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-menu-keys-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "package.json"), "{\"type\":\"module\"}");
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Script", "menu-at.js"), Path.Combine(dir.FullName, "menu-at.js"));
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Menu", "Menu.js"), Path.Combine(dir.FullName, "Menu.js"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "menu-close.test.mjs"), Path.Combine(dir.FullName, "menu-close.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "menu-close.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, output);
        }
        finally { dir.Delete(true); }
    }
}
