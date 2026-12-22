using Base.Ui;

namespace Base.Tests;

/// <summary>The practice page's parts (decision 915): the measure keys and the stage.</summary>
public class PracticeStageTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("measurekeys.label", "Bars"), ("measurekeys.only", "Practise bar {n} only"), ("measurekeys.ok", "Bar {n}: fine"), ("measurekeys.late", "Bar {n}: stuck"),
        ("practice.settings", "Settings"), ("common.back", "Back")));

    [Fact]
    public void Each_measure_is_a_link_with_its_state()
    {
        var html = Render(new MeasureKeys([new(1, "/p?m=1", MeasureState.Ok), new(2, "/p?m=2", MeasureState.Late, Current: true), new(3, "/p?m=3", InRange: false)]));
        Assert.Contains("class=\"mk in ok\" href=\"/p?m=1\"", html);
        Assert.Contains("class=\"mk in late cur\" href=\"/p?m=2\" aria-current=\"true\"", html);
        Assert.Contains("class=\"mk\" href=\"/p?m=3\"", html);
        Assert.Contains("aria-label=\"Bar 2: stuck\"", html);
    }

    [Fact]
    public void The_stage_has_its_slots_a_settings_button_only_with_a_side_and_encodes_the_words()
    {
        var html = Render(new PracticeStage { BackHref = "/x", Title = "<t>", Sub = "a & b", Sheet = new Text("sheet"), Side = new Text("side"), Keys = new Text("keys") });
        Assert.Contains("&lt;t&gt;", html); Assert.Contains("a &amp; b", html);
        Assert.Contains("<main class=\"practice-sheet\" id=\"main\">", html);
        Assert.Contains("practice-toggle", html); Assert.Contains("practice-side", html); Assert.Contains("practice-keys", html);
        var bare = Render(new PracticeStage { BackHref = "/x", Title = "t", Sheet = new Text("s"), Held = true });
        Assert.DoesNotContain("practice-toggle", bare); Assert.DoesNotContain("<main", bare);
        Assert.DoesNotContain("<script", html); Assert.DoesNotContain("style=", html);
    }
}
