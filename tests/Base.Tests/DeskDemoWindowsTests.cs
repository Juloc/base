using System.Net;
using Base.Ui;
using StartApp;

namespace Base.Tests;

/// <summary>The demo desk of the catalogue (decisions 850 to 852): its week strip is pure logic, and everything it says follows the person's language (a German person sees no English demo word).</summary>
public class DeskDemoWindowsTests
{
    [Theory]
    [InlineData(2026, 12, 21, 21)]   // a Monday: the week starts on it
    [InlineData(2026, 12, 25, 21)]   // a Friday: the week still starts on Monday the 21st
    [InlineData(2026, 12, 27, 21)]   // a Sunday: the week ends on it
    public void The_week_runs_Monday_to_Sunday_around_today_and_today_is_the_chosen_day(int y, int m, int d, int monday)
    {
        var today = new DateOnly(y, m, d);
        var week = Base.Web.Catalogue.DeskDemoWindows.Week(today);
        Assert.Equal(7, week.Count);
        Assert.Equal(monday, week[0].Head.DayOfMonth);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], week.Select(x => x.Head.Weekday));
        Assert.Single(week, x => x.Chosen);
        Assert.Equal(today.Day, week.Single(x => x.Chosen).Head.DayOfMonth);
        Assert.All(week, x => Assert.InRange(x.Due, 1, 3));
    }

    [Fact]
    public async Task A_German_person_sees_the_demo_desk_in_German_with_the_reference_windows()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var person = await kit.AddPersonAsync("Test Viewer", "viewer", "de");
        var response = await kit.Client.SendAsync(kit.Get("/base/catalog/desk", person.Token), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await StartAppKit.Html(response);
        foreach (var word in new[] { "Dateien", "Kalender", "Fotos", "Finanzen", "Nicht stören", "Frage stellen", "Geändert", "39 von 100 GB belegt", "Erledigt", "Aufgabe hinzufügen" }) Assert.Contains(word, html);
        foreach (var word in new[] { "Do not disturb", "Ask a question", "Modified" }) Assert.DoesNotContain(word, html);
        Assert.DoesNotContain("Katalog</span>", html);       // the wall shows the reference's eight apps; the Catalogue is only the desk's own place
        Assert.NotNull(Base.Web.AppIcons.FamilyPath("pages"));       // and its picture is the family picture "pages"
    }

    [Fact]
    public async Task The_demo_windows_and_the_To_Do_tile_are_programs_of_the_phone_that_the_script_never_frames()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var person = await kit.AddPersonAsync("Test Viewer", "viewer");
        var response = await kit.Client.SendAsync(kit.Get("/base/catalog/desk", person.Token), TestContext.Current.CancellationToken);
        var html = await StartAppKit.Html(response);
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Matches(html, "<section class=\"d-win[^>]*data-own").Count);       // Files and To-Do: windows made of their text, and the templates of Remote and Updates
        Assert.Matches("<a[^>]*data-app=\"todo\"[^>]*data-frame|<a[^>]*data-frame[^>]*data-app=\"todo\"", html);       // the To-Do tile opens that window, it is no link that reloads the page
    }
}
