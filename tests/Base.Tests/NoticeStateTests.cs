using Base.Ui;

namespace Base.Tests;

/// <summary>The state line of a page, a form of the notice (decision 974).</summary>
public class NoticeStateTests
{
    private static string Render(IComponent part) => HtmlWriterTests.Render((ref Html h) => part.Write(ref h), HtmlWriterTests.Texts([("t.a", "Alpha"), ("t.b", "Beta")]));

    [Theory]
    [InlineData(NoticeKind.Ok, "ok", "note", "check-circle")]
    [InlineData(NoticeKind.Warn, "warn", "note", "alert")]
    [InlineData(NoticeKind.Danger, "danger", "alert", "alert")]
    public void A_state_has_the_icon_tone_and_role_of_its_kind(NoticeKind kind, string tone, string role, string icon)
    {
        var html = Render(Notice.State(kind, "t.a", "t.b", new LinkButton("/x", "t.a")));
        Assert.StartsWith($"<div class=\"notice {tone} notice-state\" role=\"{role}\"><svg class=\"icon\"", html);
        Assert.Contains($"#{icon}\">", html);
        Assert.Contains("<div class=\"notice-text\"><b class=\"notice-say\">", html);
        Assert.Contains("</b> <span class=\"notice-more\">", html);
        Assert.Contains("</span></div><div class=\"notice-act\"><a ", html);
    }

    [Fact]
    public void Without_addition_and_button_nothing_is_written_for_them()
    {
        var html = Render(Notice.State(NoticeKind.Ok, "t.a"));
        Assert.DoesNotContain("notice-more", html);
        Assert.DoesNotContain("notice-act", html);
        Assert.EndsWith("</b></div></div>", html);
    }

    [Fact]
    public void A_ready_text_is_encoded()
    {
        var html = Render(Notice.State(NoticeKind.Danger, new Text("<b>x</b>"), new Text("a & \"b\"")));
        Assert.Contains("&lt;b&gt;x&lt;/b&gt;", html);
        Assert.Contains("a &amp; &quot;b&quot;", html);
        Assert.DoesNotContain("<b>x", html);
    }

    [Fact]
    public void A_state_is_ok_warn_or_danger() => Assert.Throws<ArgumentOutOfRangeException>(() => Notice.State(NoticeKind.Info, "t.a"));

    [Fact]
    public void The_plain_notice_is_written_as_before()
    {
        Assert.Equal("<div class=\"notice ok\" role=\"note\"><svg class=\"icon\" aria-hidden=\"true\" focusable=\"false\"><use href=\"/a/test/icons-16.svg#check-circle\"></use></svg><div class=\"notice-text\">x</div></div>", Render(Notice.Ok(new Text("x"))));
        Assert.DoesNotContain("notice-state", Render(Notice.Danger("t.a")));
    }
}
