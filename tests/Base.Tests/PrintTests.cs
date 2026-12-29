using Base.Ui;

namespace Base.Tests;

/// <summary>The printed page (decision 951): print.css is linked for paper only, the line on top is written hidden, and the button stands from the first paint where a script runs.</summary>
public class PrintTests
{
    [Fact]
    public void The_print_button_stands_from_the_start_and_has_its_icon_and_words()
    {
        var html = HtmlWriterTests.Render((ref Html h) => new PrintButton { Id = "print" }.Write(ref h), HtmlWriterTests.Texts(("print.label", "Print")));

        Assert.StartsWith("<b-print><button class=\"btn neutral\" type=\"button\" id=\"print\">", html);
        Assert.Contains("#print\"", html);          // the set's own print, in whichever drawing the size takes
        Assert.Contains(">Print</button></b-print>", html);
    }

    [Fact]
    public async Task Every_page_links_the_print_look_for_paper_only_and_has_its_line_on_top()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var member = await kit.AddPersonAsync("Test Person", "member");

        var html = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/base/catalog", member.Token)));

        Assert.Matches("<link rel=\"stylesheet\" href=\"/a/[0-9a-f]{16}/print.css\">", html);
        Assert.DoesNotContain("media=\"print\"", html);          // a stylesheet that comes after the first paint moves the page (decision 1086)
        Assert.Contains("<p class=\"print-head\">", html);
        var css = Repo.Read("src", "Base.Ui", "Theme", "print.css");
        var rules = LeanFiles.Style(css);          // on the screen it changes nothing: beside the sizes of the paper every rule stands in the one block for print
        Assert.Matches(@"^(@page[^{]*\{[^}]*\}\s*)+@media print \{", rules);
        Assert.Equal(1, rules.Split("\n}\n").Length - 1);
        Assert.Contains("color-scheme: light !important", css);
        Assert.Contains("print-color-adjust: exact", css);
        Assert.Contains("@page base-wide { size: landscape;", css);
        Assert.Contains("display: table-header-group", css);
        // the screen hides the line by a rule, not by the hidden attribute, whose !important would win over print.css
        Assert.Contains(".print-head { display: none; }", Repo.Read("src", "Base.Ui", "Styles", "elements.css"));
    }
}
