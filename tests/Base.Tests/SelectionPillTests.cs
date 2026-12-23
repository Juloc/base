using Base.Ui;

namespace Base.Tests;

/// <summary>The pill of chosen rows (<c>ActionBar.SelectionActions</c>) is one line on a computer: the server writes the "⋮" that <c>ActionPill.js</c> fills with what does not fit, before the red keys at the end.</summary>
public class SelectionPillTests
{
    [Fact]
    public void The_pill_has_a_hidden_more_key_before_its_red_keys()
    {
        var bar = new ActionBar(null, null)
        {
            Pill = true,
            SelectionForm = "rows",
            SelectionActions = [new Button("t.a") { FormId = "rows" }, new Button("t.b") { FormId = "rows" }, new Button("t.del", ButtonKind.QuietDanger) { FormId = "rows" }],
        };
        var html = HtmlWriterTests.Render((ref Html h) => bar.Write(ref h), HtmlWriterTests.Texts([("t.a", "Archive"), ("t.b", "Move"), ("t.del", "Bin"), ("bar.actions", "Actions"), ("bar.selected", "selected"), ("bar.clear", "Clear"), ("bar.more", "More")]));
        var order = new[] { "Archive", "Move", "page-more-btn", "popover id=\"rows-sel-more\"", "Bin", "pill-sel-clear" }.Select(s => html.IndexOf(s, StringComparison.Ordinal)).ToArray();
        Assert.DoesNotContain(-1, order);
        Assert.Equal(order.Order(), order);
        Assert.Matches("page-more-btn\"[^>]* hidden", html);
        Assert.Contains("flex-wrap: nowrap", Repo.Read("src", "Base.Ui", "Components", "ActionPill", "ActionPill.css"));
    }
}
