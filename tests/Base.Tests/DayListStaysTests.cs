namespace Base.Tests;

/// <summary>
/// The head of a day sticks right under what stays on top (decision 1155): the line it sticks to comes from one place, and a search row that stays has the height the stylesheet counts with. A browser shows the pixels;
/// these hold what the two files promise each other.
/// </summary>
public class DayListStaysTests
{
    private static string Css(params string[] path) => Repo.Read([.. new[] { "src", "Base.Ui" }.Concat(path)]);

    [Fact]
    public void The_line_of_a_day_head_comes_from_what_stays_on_top()
    {
        Assert.Contains(".shell { --stay-top:", Css("Components", "TopBar", "TopBar.css"));
        Assert.Contains("--day-top: var(--stay-top", Css("Styles", "legacy.css"));
        Assert.Contains("height: var(--stay-top", Css("Components", "DayList", "DayList.css"));       // the phone: what passes above the top bar is covered
    }

    // every part of the height the day heads count on is a height the stylesheet gives: the search's row, the one line of chips, the room around them
    [Theory]
    [InlineData(".page:has(.day-list)", ".page:has(> .list-bar .list-bar-search)", "calc(2 * var(--s3)) 0 var(--s3)", "3 * var(--s3)")]                 // a computer: every bar with a search
    [InlineData(".page.search-stays:has(.day-list)", ".page.search-stays:has(> .list-bar .list-bar-search)", "var(--s2) 0", "2 * var(--s2)")]       // a phone: only a search that stays
    public void The_bar_that_stays_is_as_high_as_the_day_heads_count_on(string bar, string list, string padding, string room)
    {
        var css = Css("Components", "DayList", "DayList.css");
        Assert.Contains($"{bar} > .list-bar:has(.list-bar-search) {{ position: sticky; top: var(--stay-top, 0px);", css);
        Assert.Contains($"padding: {padding};", css);
        Assert.Contains($"{list} .day-list {{ --day-top: calc(var(--stay-top, 0px) + var(--stay-row) + var(--stay-chips) + {room}); }}", css);
        Assert.Contains("> .list-bar-row { height: var(--stay-row); }", css);
        Assert.Contains("> .list-bar-chips { flex-wrap: nowrap; height: var(--touch);", css);
    }
}
