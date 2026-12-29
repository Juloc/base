using Base.Ui;

namespace Base.Tests;

/// <summary>OverPanel: its close key carries two signs (the cross, and the arrow back when another panel lies under it) and one of them is hidden, stronger than the kit's rule that shows the sign of a button.</summary>
public class OverPanelTests
{
    [Fact]
    public void The_close_key_is_a_button_of_the_kit_and_shows_one_of_its_two_signs()
    {
        var html = HtmlWriterTests.Render((ref Html h) => new OverPanel("p", "common.close").Write(ref h), HtmlWriterTests.Texts(("common.close", "Close")));
        Assert.Contains("class=\"btn icon-only over-key\"", html);
        Assert.Contains("over-x", html);
        Assert.Contains("over-back", html);
        var css = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "OverPanel", "OverPanel.css"));
        Assert.Contains(".over-head > .over-key > .icon.over-back, .over-panel:popover-open ~ .over-panel .over-key > .icon.over-x { display: none; }", css);
        Assert.Contains(".over-panel:popover-open ~ .over-panel .over-key > .icon.over-back { display: block; }", css);
    }
}
