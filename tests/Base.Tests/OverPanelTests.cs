using Base.Ui;

namespace Base.Tests;

/// <summary>OverPanel: its close key is a button of the kit and carries two signs, the cross and the arrow back; which one is seen is measured in the browser (OverPanelBrowserTests).</summary>
public class OverPanelTests
{
    [Fact]
    public void The_close_key_is_a_button_of_the_kit_and_carries_both_signs()
    {
        var html = HtmlWriterTests.Render((ref Html h) => new OverPanel("p", "common.close").Write(ref h), HtmlWriterTests.Texts(("common.close", "Close")));
        Assert.Contains("class=\"btn icon-only over-key\"", html);
        Assert.Contains("over-x", html);
        Assert.Contains("over-back", html);
    }
}
