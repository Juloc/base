using Base.Ui;

namespace Base.Tests;

/// <summary>The status area (decision 850): the pure words and numbers a desktop tray and a phone status bar share, and the one markup rule that matters (the notice number is never a window count).</summary>
public class TrayTests
{
    private static AppEntry App(string id) => new(id, id, "/icon.svg", "/");

    [Theory]
    [InlineData(-3, "")]
    [InlineData(0, "")]
    [InlineData(1, "1")]
    [InlineData(99, "99")]
    [InlineData(100, "99+")]
    public void The_notice_badge_shows_nothing_at_zero_the_number_to_99_and_99_plus_above(int count, string expected) => Assert.Equal(expected, TrayText.Badge(count));

    [Fact]
    public void The_total_is_the_given_number_or_else_the_sum_of_the_apps_and_never_negative()
    {
        TrayApp[] apps = [new(App("a"), 2), new(App("b"), 3), new(App("c"), -4)];
        Assert.Equal(5, TrayText.Total(0, apps));
        Assert.Equal(7, TrayText.Total(7, apps));
        Assert.Equal(0, TrayText.Total(0, []));
        Assert.Equal(5, new TrayData { Apps = apps }.Total);
    }

    [Fact]
    public void The_apps_with_notices_come_most_first_at_most_the_room_and_the_rest_is_counted()
    {
        TrayApp[] apps = [new(App("a"), 1), new(App("b"), 0), new(App("c"), 9), new(App("d"), 4), new(App("e"), 2)];
        var shown = TrayText.Noisy(apps, 2);
        Assert.Equal(["c", "d"], shown.Select(a => a.App.Id));
        Assert.Equal(2, TrayText.More(apps, 2));
        Assert.Equal(0, TrayText.More(apps, 4));
    }

    [Theory]
    [InlineData(24.4, "24 %")]
    [InlineData(24.5, "25 %")]
    [InlineData(-5, "0 %")]
    [InlineData(140, "100 %")]
    public void A_load_is_a_short_word_between_0_and_100(double value, string expected) => Assert.Equal(expected, TrayText.Percent(value));

    [Fact]
    public void The_time_is_24_hours_in_the_zone_given()
    {
        var at = new DateTimeOffset(2026, 12, 18, 22, 41, 5, TimeSpan.Zero);
        Assert.Equal("22:41", TrayText.Time(at, TimeZoneInfo.Utc));
        Assert.Equal("23:41", TrayText.Time(at, TimeZoneInfo.CreateCustomTimeZone("plus1", TimeSpan.FromHours(1), "plus1", "plus1")));
        Assert.Equal("09:05", TrayText.Time(new DateTimeOffset(2026, 12, 18, 9, 5, 0, TimeSpan.Zero), TimeZoneInfo.Utc));
    }

    [Fact]
    public void The_notice_count_per_app_counts_the_unread_by_the_apps_name_and_skips_read_and_unknown_ones()
    {
        AppEntry[] apps = [App("mail"), App("files"), App("todo")];
        NoticeEntry Entry(string app, bool read) => new(1, app, "t", "", null, "info", DateTimeOffset.UnixEpoch, read);
        var counts = TrayText.PerApp([Entry("todo", false), Entry("mail", false), Entry("MAIL", false), Entry("mail", true), Entry("files", true), Entry("gone", false)], apps);
        Assert.Equal(["mail", "todo"], counts.Select(c => c.App.Id));              // the order of the apps; files has only read ones, gone is no app
        Assert.Equal([2, 1], counts.Select(c => c.Count));
        Assert.Equal(3, TrayText.Total(0, counts));
        Assert.Empty(TrayText.PerApp([], apps));
    }
}
