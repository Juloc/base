using Base.Ui;

namespace Base.Tests;

public class NeedsListTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h),
        HtmlWriterTests.Texts([.. new[] { "title", "now", "soon", "all", "less", "done" }.Select(k => ("needs." + k, k))]));

    private static Need[] Of(int now, int soon) =>
        [.. Enumerable.Range(1, now).Select(i => new Need("now-" + i, Ic.Alert, "Now " + i) { Step = NeedStep.Now }),
            .. Enumerable.Range(1, soon).Select(i => new Need("soon-" + i, Ic.Clock, "Soon " + i) { Step = NeedStep.Soon })];

    private static int Rows(string html, string step) => System.Text.RegularExpressions.Regex.Count(html, "id=\"needs-" + step + "-\\d+\"");

    [Theory]
    [InlineData(0, 3, 3)]
    [InlineData(0, 5, 3)]
    [InlineData(1, 1, 1)]
    [InlineData(1, 4, 2)]
    [InlineData(2, 5, 3)]
    [InlineData(3, 1, 1)]
    [InlineData(5, 0, 0)]
    [InlineData(6, 2, 2)]
    public void Now_shows_all_and_soon_about_as_many_as_stand_beside_it(int now, int soon, int soonShown)
    {
        Assert.Equal((now, soonShown), NeedsPlan.Shown(now, soon, all: false));
        Assert.Equal((now, soon), NeedsPlan.Shown(now, soon, all: true));
        var html = Render(new NeedsList(Of(now, soon)) { Lanes = true, MoreHref = "/x?all=1" });
        Assert.Equal(now, Rows(html, "now"));
        Assert.Equal(soonShown, Rows(html, "soon"));
        Assert.Equal(soon > soonShown, html.Contains("href=\"/x?all=1\""));
        Assert.Equal(now > 0 && soon > 0, html.Contains("nl-two"));
    }

    [Fact]
    public void Every_now_row_is_written_and_a_long_column_is_set_closer()
    {
        var html = Render(new NeedsList(Of(30, 0)) { Lanes = true });
        Assert.Equal(30, Rows(html, "now"));
        Assert.Contains("nl-tight", html);
        Assert.DoesNotContain("nl-more", html);
        Assert.DoesNotContain("nl-tight", Render(new NeedsList(Of(5, 0)) { Lanes = true }));
    }

    [Theory]
    [InlineData(1, 2, "nl-under-now")]
    [InlineData(3, 1, "nl-under-soon")]
    [InlineData(2, 2, null)]
    [InlineData(2, 0, null)]
    public void The_quiet_lines_stand_under_the_shorter_column_and_have_no_keys(int now, int soon, string? under)
    {
        var note = new Need("off", Ic.Monitor, "Off") { Step = NeedStep.Note, First = new LinkButton("/x", "needs.all") };
        var html = Render(new NeedsList([.. Of(now, soon), note]) { Lanes = true, MoreHref = "/x" });
        if (under is null) Assert.DoesNotContain("nl-under-", html);
        else Assert.Contains(under, html);
        Assert.Contains("<ul class=\"nl-know\">", html);
        Assert.DoesNotContain("nl-keys", html);
        Assert.True(html.IndexOf("nl-know", StringComparison.Ordinal) > html.LastIndexOf("nl-tray", StringComparison.Ordinal));
    }

    [Fact]
    public void A_done_row_stays_and_no_longer_counts()
    {
        var html = Render(new NeedsList([.. Of(2, 0), new Need("done", Ic.Check, "Done") { Step = NeedStep.Now, Done = true }]) { Lanes = true });
        Assert.Contains("<span class=\"nl-count\">2</span>", html);
        Assert.Contains("nl-sign nl-done", html);
        Assert.Contains("id=\"needs-done\"", html);
    }

    [Fact]
    public void A_list_without_steps_shows_two_rows_and_a_link_to_the_rest()
    {
        Need[] needs = [.. Enumerable.Range(1, 4).Select(i => new Need("n" + i, Ic.Alert, "Thing " + i) { Second = new LinkButton("/x/" + i, "needs.all") { IconName = Ic.Eye } })];
        var html = Render(new NeedsList(needs) { MoreHref = "/x?all=1" });
        Assert.Contains("<span class=\"nl-open\">4</span>", html);
        Assert.Contains("id=\"needs-n2\"", html);
        Assert.DoesNotContain("id=\"needs-n3\"", html);
        Assert.Contains("href=\"/x?all=1\"", html);
        Assert.Contains("id=\"needs-n4\"", Render(new NeedsList(needs) { All = true, MoreHref = "/x" }));
        var alone = Render(new NeedsList(needs) { Headless = true });
        Assert.DoesNotContain("<h2", alone);
        Assert.Contains("id=\"needs-n4\"", alone);
        Assert.Throws<InvalidOperationException>(() => Render(new NeedsList(needs)));
    }

    [Fact]
    public void An_empty_list_says_so_and_empty_columns_write_the_element_alone()
    {
        Assert.Contains("class=\"empty compact\"", Render(new NeedsList([])));
        Assert.Equal("<b-needs class=\"nl nl-columns\" id=\"needs\"></b-needs>", Render(new NeedsList([]) { Lanes = true }));
    }

    [Fact]
    public void A_row_can_lead_somewhere_and_have_a_picture_of_its_own_until_it_is_done()
    {
        var need = new Need("x", Ic.Alert, "Title") { Href = "/x?a=1&b=\"2", Lead = new El(Tag.I, new Text("pic")) };
        var html = Render(new NeedsList([need]));
        Assert.Contains("<a class=\"nl-to\" href=\"/x?a=1&amp;b=&quot;2\">Title</a>", html);
        Assert.Contains("<i>pic</i>", html);
        Assert.DoesNotContain("nl-sign", html);
        Assert.Contains("nl-sign nl-done", Render(new NeedsList([need with { Done = true }])));
        Assert.DoesNotContain("nl-to", Render(new NeedsList([new Need("y", Ic.Alert, "Title")])));
    }

    [Fact]
    public void A_title_and_a_line_are_written_encoded_and_an_id_is_checked()
    {
        var html = Render(new NeedsList([new Need("x", Ic.Alert, "<b>Title</b>", "a & <i>b</i>")]));
        Assert.Contains("&lt;b&gt;Title&lt;/b&gt;", html);
        Assert.DoesNotContain("<b>Title", html);
        Assert.DoesNotContain("<i>", html);
        Assert.Throws<ArgumentException>(() => Render(new NeedsList([new Need("a b", Ic.Alert, "x")])));
        Assert.Throws<ArgumentException>(() => Render(new NeedsList([new Need("a", Ic.Alert, "x"), new Need("a", Ic.Alert, "y")])));
    }
}
