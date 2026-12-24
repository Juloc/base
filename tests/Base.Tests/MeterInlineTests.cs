using Base.Ui;

namespace Base.Tests;

/// <summary>A meter in one line (decision 1032): what it writes for each width, for the limits and for no value, and that the other meters are as they were.</summary>
public class MeterInlineTests
{
    private static string Render(IComponent c, params (string, string)[] texts) =>
        HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(texts));

    [Theory]
    [InlineData(MeterSize.Auto, "meter-row meter-inline")]
    [InlineData(MeterSize.Narrow, "meter-row meter-inline meter-narrow")]
    [InlineData(MeterSize.Bar, "meter-row meter-inline meter-upright")]
    [InlineData(MeterSize.Words, "meter-row meter-inline meter-words")]
    public void Each_width_has_the_same_markup_and_its_own_class(MeterSize size, string classes)
    {
        var html = Render(new Meter(62, 100) { Inline = true, InlineSize = size, Text = "62 of 100", Form = PartForm.A });
        Assert.StartsWith("<b-meter class=\"" + classes + "\" role=\"meter\"", html);
        Assert.Contains("<span class=\"meter-text\">62 of 100</span><span class=\"meter-pct\">62 %</span><span class=\"meter\"><i class=\"mfill meter-w-62\"></i></span></b-meter>", html);
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public void The_full_words_are_in_the_title_and_the_accessible_name()
    {
        var html = Render(new Meter(21.4, 32) { Inline = true, LabelText = "Memory <1>", Text = "21.4 / 32 GB" });
        Assert.Contains("aria-label=\"Memory &lt;1&gt;: 21.4 / 32 GB\"", html);
        Assert.Contains("aria-valuemax=\"100\" aria-valuenow=\"67\" aria-valuetext=\"21.4 / 32 GB\" title=\"21.4 / 32 GB\" data-name=\"Memory &lt;1&gt;\"", html);
        var keys = Render(new Meter(3, 10) { Inline = true, LabelKey = "t.label", TextKey = "t.left" }, ("t.label", "Label"), ("t.left", "{value} left of {max}"));
        Assert.Contains("aria-label=\"Label: 3 left of 10\"", keys);
        Assert.Contains("title=\"23 %\"", Render(new Meter(23, 100) { Inline = true }));
    }

    [Theory]
    [InlineData(74.9, "")]
    [InlineData(75, "warn")]
    [InlineData(89.9, "warn")]
    [InlineData(90, "danger")]
    public void The_limits_pick_the_tone_and_stand_on_the_element_for_the_script(double value, string tone)
    {
        var html = Render(new Meter(value, 100) { Inline = true, WarnAt = 75, DangerAt = 90, Form = PartForm.A });
        Assert.StartsWith("<b-meter class=\"meter-row meter-inline" + (tone.Length > 0 ? " " + tone : "") + "\" ", html);
        Assert.Contains("data-warn=\"75\" data-danger=\"90\"", html);
    }

    [Fact]
    public void An_own_tone_wins_over_the_limits_and_no_limit_picks_none()
    {
        var own = Render(new Meter(95, 100) { Inline = true, WarnAt = 75, DangerAt = 90, Tone = "ok", Form = PartForm.A });
        Assert.StartsWith("<b-meter class=\"meter-row meter-inline ok\" ", own);
        Assert.DoesNotContain("data-warn", own);
        Assert.DoesNotContain("data-danger", own);
        Assert.StartsWith("<b-meter class=\"meter-row meter-inline\" ", Render(new Meter(99, 100) { Inline = true, Form = PartForm.A }));
    }

    [Fact]
    public void No_value_is_an_empty_bar_and_a_dash()
    {
        var html = Render(new Meter((double?)null, 100) { Inline = true, LabelText = "Disk", Text = "ignored", WarnAt = 0, Form = PartForm.A });
        Assert.StartsWith("<b-meter class=\"meter-row meter-inline\" ", html);
        Assert.Contains("aria-label=\"Disk: ", html);
        Assert.DoesNotContain("ignored", html);
        Assert.Contains("<i class=\"mfill meter-w-0\"></i>", html);
        var dash = System.Net.WebUtility.HtmlDecode(html);
        Assert.Contains("<span class=\"meter-text\">\u2013</span><span class=\"meter-pct\">\u2013</span>", dash);
    }

    [Fact]
    public void A_meter_that_is_not_inline_is_as_before_and_refuses_what_only_the_line_has()
    {
        Assert.Equal(
            "<div class=\"meter-row\" role=\"meter\" aria-valuemin=\"0\" aria-valuemax=\"100\" aria-valuenow=\"50\" aria-valuetext=\"50 %\"><div class=\"meter-head\"><span class=\"meter-text\">50 %</span></div><span class=\"meter\"><i class=\"mfill meter-w-50\"></i></span></div>",
            Render(new Meter(50, 100) { Form = PartForm.A }));
        Assert.Equal(Render(new Meter(50, 100)), Render(new Meter((double?)50, 100)));
        Assert.Throws<InvalidOperationException>(() => Render(new Meter((double?)null, 100)));
        Assert.Throws<InvalidOperationException>(() => Render(new Meter(1, 2) { WarnAt = 80 }));
        Assert.Throws<InvalidOperationException>(() => Render(new Meter(1, 2) { DangerAt = 80 }));
    }

    [Fact]
    public void The_script_of_the_line_listens_to_the_two_attributes_and_the_phone_row_keeps_only_the_words()
    {
        var js = Repo.Read("src", "Base.Ui", "Components", "Meter", "Meter.js");
        Assert.Contains("observedAttributes = ['data-value', 'data-text']", js);
        var css = Repo.Read("src", "Base.Ui", "Components", "Meter", "Meter.css");
        Assert.Contains(".t-sub-m .meter-row.meter-inline > :is(.meter-pct, .meter) { display: none; }", css);
    }
}
