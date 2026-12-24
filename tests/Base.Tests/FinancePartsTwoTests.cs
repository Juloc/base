using Base.Ui;

namespace Base.Tests;

/// <summary>The parts of the money pages (decision 959): what data says is written encoded, and a part without its new option is written as before. No database.</summary>
public class FinancePartsTwoTests
{
    private static readonly TextSet Texts = HtmlWriterTests.Texts(("k", "K"), ("day.today", "Today"), ("day.yesterday", "Yesterday"), ("day.tomorrow", "Tomorrow"), ("day.earlier", "Earlier"), ("table.select", "Select"), ("meter.x", "x"));

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), Texts);

    private static readonly DateOnly Day = new(2026, 11, 30);

    private static DayList<DateOnly> Days() => new([Day.AddDays(1), Day], static d => d, "k", static (ref Html h, DateOnly d) => h.Text("<i>")) { Today = Day };

    [Fact]
    public void Titles_names_values_and_addresses_are_text()
    {
        const string bad = "<b>\"x\"";
        var share = Render(new ShareBar("k", new Share(bad, 1, bad, 2)) { Total = bad });
        var head = Render(new ItemHead { NameText = bad, Figures = [new(null, new Text(bad))], Tiles = [new(Ic.Info, "k", new Text(bad)) { Href = "/a?q=\"><b>" }] });
        var row = Render(new ListRow(null, new Text(bad), null, new RowAmount(new Text(bad))) { Slot = new Text(bad), Fold = [new Text(bad)] });
        foreach (var html in new[] { share, head, row, Render(Days()) })
        {
            Assert.DoesNotContain("<b>\"", html);
            Assert.DoesNotContain("<i>", html);
        }
    }

    [Fact]
    public void Without_the_options_nothing_changes()
    {
        var days = Render(Days());
        Assert.DoesNotContain("day-cards", days);
        Assert.DoesNotContain("day-divider", days);
        var row = Render(new ListRow(null, new Text("a"), null));
        Assert.Equal("<li><div class=\"row wrap\"><div class=\"g\"><span class=\"rn\">a</span></div></div></li>", row);
        var head = Render(new ItemHead { NameText = "a" });
        Assert.DoesNotContain("ih-", head);
        Assert.StartsWith("<div class=\"item-head\"><section class=\"card flush\">", head);
        var button = Render(new DaySelectButton());
        Assert.DoesNotContain("<svg", button);
        Assert.Contains("class=\"btn ghost\"", button);
    }

    [Fact]
    public void A_divider_stands_between_days_to_come_and_today_and_a_folding_row_is_no_link()
    {
        var html = Render(new DayList<DateOnly>([Day.AddDays(1), Day], static d => d, "k", static (ref Html h, DateOnly d) => h.Text("t")) { Today = Day, HeadAbove = true, DividerKey = "k" });
        Assert.Contains("day-cards", html);
        Assert.True(html.IndexOf("day-divider", StringComparison.Ordinal) > html.IndexOf("20261201", StringComparison.Ordinal) && html.IndexOf("day-divider", StringComparison.Ordinal) < html.IndexOf("20261130", StringComparison.Ordinal));
        Assert.Throws<InvalidOperationException>(() => Render(new ListRow(null, new Text("a"), null) { Href = "/a", Fold = [new Text("b")] }));
    }
}
