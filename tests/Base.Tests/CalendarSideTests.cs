using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>A calendar in the frame (decision 910): the page's part of the side menu and the bar in a phone's top bar, on the catalogue's sample page.</summary>
public class CalendarSideTests
{
    [Fact]
    public async Task The_part_stands_between_places_and_foot_and_the_bar_stands_in_the_top_bar()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var member = await kit.AddPersonAsync("Test Person", "member", "en");
        async Task<string> Get(string url) => await StartAppKit.Html(await kit.Client.SendAsync(kit.Get(url, member.Token)));

        var html = await Get("/base/catalog/calendar");
        var aside = Regex.Match(html, "<aside class=\"side\">.*?</aside>", RegexOptions.Singleline).Value;
        Assert.Matches("(?s)<div class=\"side-scroll\"><nav class=\"nav\".*?</nav><div class=\"side-slot\">.*class=\"minimonth\".*class=\"callist\".*</div></div><nav class=\"nav nav-foot\"", aside);
        var head = Regex.Match(html, "<header class=\"shell-head.*?</header>", RegexOptions.Singleline).Value;
        Assert.Contains("<div class=\"top-slot\"><b-caltop class=\"slot-phone cal-top\">", head);
        Assert.Contains("popovertarget=\"cal-views\"", head);
        Assert.Contains("data-sheet=\"cal-date\"", head);
        Assert.Contains("data-swipe=\"next\"", head);
        Assert.Contains("data-swap=\"sheet-c0\"", head);                       // the calendars under the views
        Assert.Contains("data-swap=\"side-c0\"", aside);
        Assert.Contains("#cal-date\"", head);                                  // the month's arrows open the sheet again
        Assert.Contains("<div class=\"calbar in-top\"", html);
        Assert.Contains("c/CalendarTop.css", html);
        Assert.Contains("c/SideSlot.css", html);

        // without a part the menu is as ever, and under the settings the menu holds the areas, not the part
        var plain = await Get("/base/catalog");
        Assert.DoesNotContain("side-scroll", plain);
        Assert.DoesNotContain("side-slot", plain);
        Assert.DoesNotContain("c/SideSlot.css", plain);
    }

    [Fact]
    public void A_bar_without_a_month_links_the_date_and_puts_today_on_top_of_the_views()
    {
        var bar = new CalendarBar("/t", "/p", "/n", "long", "short", "/date", "v.week", MenuItem.Link("v.day", "/day")) { InTopBar = true };
        var html = HtmlWriterTests.Render((ref Html h) => bar.Top.Write(ref h), HtmlWriterTests.Texts(
            ("calbar.today", "Today"), ("calbar.date", "Choose"), ("calbar.view", "Views"), ("calbar.previous", "Back"), ("calbar.next", "On"), ("swipe.label", "Steps"), ("v.week", "Week"), ("v.day", "Day")));
        Assert.Contains("<a class=\"cal-date\" href=\"/date\" title=\"Choose\">", html);
        Assert.DoesNotContain("data-sheet", html);
        Assert.True(html.IndexOf("href=\"/t\"", StringComparison.Ordinal) < html.IndexOf("href=\"/day\"", StringComparison.Ordinal));
    }
}
