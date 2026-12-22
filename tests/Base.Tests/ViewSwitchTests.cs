using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>The view switch of the filter bar: its links keep the filter and the rest of the address, encoded, and the current form is marked.</summary>
public class ViewSwitchTests
{
    private static TextSet Texts => HtmlWriterTests.Texts(("s", "Search"), ("f.state", "State"), ("f.open", "Open"), ("f.all", "All"), ("v.c", "Cards"), ("v.t", "Table"), ("viewswitch.label", "View"),
        ("filterbar.title", "Filter"), ("filterbar.apply", "Apply"), ("filterbar.clear", "Clear {name}"), ("toolbar.active", "Active"), ("toolbar.remove", "Remove {name}"), ("common.search", "Search"), ("common.close", "Close"), ("common.back", "Back"), ("dropdown.search", "Search"), ("dropdown.nothing", "Nothing"));

    private static string Render(IComponent c)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var h = new Html(buffer, Texts, "form-token");
        c.Write(ref h);
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static ViewSwitch Views(string? current) => new("view", current, new ViewChoice("cards", "v.c", Ic.Grid), new ViewChoice("table", "v.t", Ic.List));

    private static FilterBar Bar(string? current) => new("s", "/r", [FilterItem.Select("state", "f.state", [new("all", "f.all"), new("open", "f.open")], "open", "all")])
    {
        SearchValue = "a&b \"c\"", Keep = [("sort", "x=1")], Views = Views(current),
    };

    private static string[] Links(string html) => [.. Regex.Matches(Regex.Match(html, "<div class=\"view-switch\".*?</div>").Value, "<a [^>]*>").Select(m => m.Value)];

    private static string Href(string link) => System.Net.WebUtility.HtmlDecode(Regex.Match(link, "href=\"([^\"]*)\"").Groups[1].Value);

    [Fact]
    public void The_links_keep_the_search_the_filter_and_the_kept_parts_encoded()
    {
        var links = Links(Render(Bar("table")));
        Assert.Equal(["/r?sort=x%3D1&view=cards&q=a%26b%20%22c%22&state=open", "/r?sort=x%3D1&view=table&q=a%26b%20%22c%22&state=open"], links.Select(Href));
        Assert.DoesNotContain("aria-current", links[0]);
        Assert.Contains("aria-current=\"true\"", links[1]);
        Assert.Contains("aria-label=\"Table\"", links[1]);
    }

    [Fact]
    public void The_form_carries_the_view_and_an_unknown_one_is_the_first()
    {
        var html = Render(Bar("<x>"));
        Assert.Equal(2, Regex.Matches(html, "<input type=\"hidden\" name=\"view\" value=\"cards\"").Count);
        Assert.Contains("aria-current=\"true\"", Links(html)[0]);
        Assert.DoesNotContain("<x>", html);
    }

    [Fact]
    public void One_or_four_forms_and_the_name_in_Keep_are_refused()
    {
        var one = new ViewChoice("a", "v.c", Ic.Grid);
        Assert.Throws<ArgumentException>(() => new ViewSwitch("view", null, one));
        Assert.Throws<ArgumentException>(() => new ViewSwitch("view", null, one, one, one, one));
        Assert.Throws<InvalidOperationException>(() => Render(new FilterBar("s", "/r", []) { Keep = [("view", "cards")], Views = Views(null) }));
    }
}
