using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The keyboard shortcuts of a page (decision 950): the markup, the switch of the person and, in node, the guards of the script.</summary>
public class PageKeysTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("keys.title", "Keys"), ("keys.switch", "Single keys"), ("keys.help", "This list"), ("t.today", "Today"), ("t.new", "New"),
        ("common.close", "Close"), ("common.save", "Save"), ("save.failed", "Failed"), ("save.done", "Saved")));

    [Fact]
    public void Each_key_is_a_link_or_names_its_control_and_the_sheet_lists_the_keys_in_words()
    {
        var html = Render(new PageKeys(Shortcut.Go("t", "t.today", "/c?day=1&v=d"), Shortcut.Press("c", "t.new", "new-entry"), Shortcut.Go("left", "t.today", "/c")));

        Assert.Contains("<b-keys hidden><a data-key=\"t\" href=\"/c?day=1&amp;v=d\"></a><span data-key=\"c\" data-press=\"new-entry\"></span>", html);
        Assert.Contains("<a data-help href=\"#page-keys\"></a></b-keys>", html);
        Assert.Contains("<b-sheet class=\"quick-sheet\" id=\"page-keys\"", html);
        Assert.Contains("<div class=\"keys-row\"><dt><kbd>T</kbd></dt><dd>Today</dd></div>", html);
        Assert.Contains("<kbd>←</kbd>", html);
        Assert.Contains("<dt><kbd>?</kbd></dt><dd>This list</dd>", html);
        Assert.DoesNotContain("<form", html);                        // nobody is signed in: nothing to keep
        Assert.DoesNotContain("<script", html);
    }

    [Theory]
    [InlineData("T")]
    [InlineData("1")]
    [InlineData("?")]
    [InlineData("enter")]
    public void A_key_is_one_letter_or_an_arrow(string key) => Assert.Throws<ArgumentException>(() => Shortcut.Go(key, "t.today", "/c"));

    [Fact]
    public void A_key_named_twice_and_an_address_elsewhere_are_refused()
    {
        Assert.Throws<ArgumentException>(() => Render(new PageKeys(Shortcut.Go("t", "t.today", "/c"), Shortcut.Go("t", "t.new", "/n"))));
        Assert.ThrowsAny<Exception>(() => Render(new PageKeys(Shortcut.Go("t", "t.today", "javascript:alert(1)"))));
    }

    [Fact]
    public void A_menu_entry_shows_its_key_and_the_entry_of_the_list_leads_to_it()
    {
        var html = Render(new Menu("keys.title", MenuItem.Link("t.new", "/n") with { Key = "c" }, PageKeys.Entry()));

        Assert.Contains("<kbd class=\"menu-key\" aria-hidden=\"true\">C</kbd>", html);
        Assert.Contains("href=\"#page-keys\"", html);
    }

    [Fact]
    public async Task The_person_turns_the_keys_off_and_the_next_page_knows_it()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var member = await kit.AddPersonAsync("Test Person", "member");
        async Task<string> Catalogue() => await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/base/catalog?group=calendar", member.Token)));

        var before = await Catalogue();
        Assert.Matches("<input type=\"checkbox\" role=\"switch\" name=\"page_keys\" value=\"1\" checked><span", before);
        Assert.Contains("<kbd class=\"menu-key\"", before);
        var token = Regex.Match(before, "name=\"_token\" value=\"([^\"]+)\"").Groups[1].Value;

        // an unticked box sends nothing but the name of the form
        var saved = await kit.Client.SendAsync(kit.Post("/preferences", member, token, [new("page_keys_form", "1")]));
        Assert.Equal(System.Net.HttpStatusCode.SeeOther, saved.StatusCode);

        var after = await Catalogue();
        Assert.Matches("<input type=\"checkbox\" role=\"switch\" name=\"page_keys\" value=\"1\"><span", after);
        Assert.DoesNotContain("<kbd class=\"menu-key\"", after);
    }

    [Fact]
    public async Task What_the_script_leaves_alone_is_checked_in_node()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-keys-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "PageKeys", "PageKeys.js"), Path.Combine(dir.FullName, "PageKeys.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "page-keys.test.mjs"), Path.Combine(dir.FullName, "page-keys.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "page-keys.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void A_key_opens_a_dialog_page_over_the_page_only_when_it_says_so()
    {
        Assert.Contains("data-dialog", Render(new PageKeys(Shortcut.Go("c", "t.new", "/n") with { Dialog = true })));
        Assert.DoesNotContain("data-dialog", Render(new PageKeys(Shortcut.Go("c", "t.new", "/n"))));
    }
}
