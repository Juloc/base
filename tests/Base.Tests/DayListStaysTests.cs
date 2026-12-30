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

    [Theory]
    [InlineData(".page:has(.day-list)", ".page:has(> .list-bar .list-bar-search)", "var(--s3)")]                      // a computer: every bar with a search
    [InlineData(".page.search-stays:has(.day-list)", ".page.search-stays:has(> .list-bar .list-bar-search)", "var(--s2)")]   // a phone: only a search that stays
    public void A_search_row_that_stays_is_as_high_as_the_day_heads_count_on(string row, string list, string room)
    {
        var css = Css("Components", "DayList", "DayList.css");
        var height = $"max(var(--input-h), var(--control-h)) + 2 * {room}";
        Assert.Contains($"{row} > .list-bar > .list-bar-row:has(.list-bar-search) {{ position: sticky; top: var(--stay-top, 0px); z-index: 15; box-sizing: border-box; height: calc({height});", css);
        Assert.Contains($"{list} .day-list {{ --day-top: calc(var(--stay-top, 0px) + {height}); }}", css);
    }
}
