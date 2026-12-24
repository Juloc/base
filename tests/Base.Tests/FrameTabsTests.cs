using Base.Ui;

namespace Base.Tests;

/// <summary>FrameTabs (decision 962): the model in node, and what the server writes.</summary>
public class FrameTabsTests
{
    [Fact]
    public async Task The_model_opens_once_steps_round_moves_closes_and_believes_nothing_it_kept() =>
        await NodeRun.Test("frame-tabs.test.mjs", TestContext.Current.CancellationToken, "FrameTabs/FrameTabsModel.js");

    [Fact]
    public void A_frame_in_the_back_keeps_its_size()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "FrameTabs", "FrameTabs.css");
        Assert.Contains("iframe { position: absolute; inset: 0; width: 100%; height: 100%; border: 0; visibility: hidden; }", css);
        Assert.DoesNotContain("iframe.front { display", css);
    }
}
