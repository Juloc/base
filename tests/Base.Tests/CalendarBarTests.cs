using Base.Ui;

namespace Base.Tests;

/// <summary>The markup of the one-line bar of a calendar (decision 893).</summary>
public class CalendarBarTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("calbar.label", "Bar"), ("calbar.today", "Today"), ("calbar.previous", "Back"), ("calbar.next", "On"), ("calbar.date", "Choose"), ("calbar.view", "Views"),
        ("v.week", "Week"), ("v.day", "Day")));

    private static CalendarBar Bar(bool dialog = false, IComponent? trailing = null) =>
        new("/t", "/p", "/n", "21–27 December", "Week 52", "/date?d=1&v=week", "v.week", MenuItem.Link("v.day", "/day"), MenuItem.Link("v.week", "/week", current: true))
        { DateDialog = dialog, Trailing = trailing };

    [Fact]
    public void Both_wordings_of_the_date_are_in_the_markup_and_the_bar_is_links_and_a_details_menu()
    {
        var html = Render(Bar());
        Assert.Contains("<span class=\"calbar-long\">21–27 December</span><span class=\"calbar-short\">Week 52</span>", html);
        Assert.Contains("href=\"/t\">Today</a>", html);
        Assert.Contains("href=\"/p\" aria-label=\"Back\"", html);
        Assert.Contains("href=\"/n\" aria-label=\"On\"", html);
        Assert.Contains("<details class=\"menu-wrap\">", html);
        Assert.Contains("href=\"/week\" aria-current=\"true\"", html);
        Assert.DoesNotContain("<button", html);                            // nothing that needs script
        Assert.DoesNotContain("data-dialog", html);
        Assert.DoesNotContain("calbar-extra", html);
    }

    [Fact]
    public void The_date_link_can_open_as_a_dialog_and_a_trailing_part_stands_before_the_menu()
    {
        var html = Render(Bar(dialog: true, trailing: new Text("search")));
        Assert.Contains("href=\"/date?d=1&amp;v=week\" title=\"Choose\" data-dialog", html);
        Assert.True(html.IndexOf("calbar-extra", StringComparison.Ordinal) < html.IndexOf("<details", StringComparison.Ordinal));
    }

    [Fact]
    public void The_style_hides_the_other_wording_from_everyone_and_a_quarter_hour_block_is_high_enough()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "CalendarBar", "CalendarBar.css");
        Assert.Contains(".calbar-date > .calbar-short { display: none; }", css);                 // display none: a screen reader does not read it either
        Assert.Contains(".calbar-date > .calbar-long { display: none; }", css);
        Assert.Matches(@"\.tg-block\.tg-s-1 \{[^}]*min-height: 17px", Repo.Read("src", "Base.Ui", "Components", "TimeGrid", "TimeGrid.css"));
    }
}
