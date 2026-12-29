using Base.Ui;

namespace Base.Tests;

/// <summary>A phone comes back to the program it left in front (decision 1132): the server draws it with the first paint from the cookie of <c>DeskFront.js</c>, only among the windows the host gave and only at a page of the window's own origin.</summary>
public class DeskFrontTests
{
    private const string Files = "https://files.example.com/";

    [Fact]
    public Task The_cookie_the_message_and_the_pull_of_the_script() => NodeRun.Test("desk-front.test.mjs", TestContext.Current.CancellationToken, "DeskFront.js", "DeskOpenFilter.js", "FramePull.js");

    private static DeskWin Window(string app, string href, bool live = true) =>
        new(new AppEntry(app, app, "/icon.svg", href), new DeskWindow(app, href, 0.1, 0.1, 0.5, 0.5, "normal"), new Text(app)) { Live = live };

    [Fact]
    public void The_window_of_the_app_at_its_address_else_its_last_one_else_none()
    {
        DeskWin[] windows = [Window("julos", "/settings"), Window("julos", "/store"), Window("files", Files), Window("off", "https://off.example.com/", live: false)];
        int Find(string value) => DeskFront.Read(value)?.Find(windows, w => w.Live) ?? -1;
        Assert.Equal(0, Find("julos\n/settings\n"));
        Assert.Equal(2, Find("files\nhttps://elsewhere.example.com/\n"));
        Assert.Equal(-1, Find("off\nhttps://off.example.com/\n"));       // a window that shows no program
        Assert.Equal(-1, Find("mail\n/mail\n"));
        Assert.Equal(-1, Find("files"));
        Assert.Equal(-1, Find(""));
    }

    [Theory]
    [InlineData(Files, "https://files.example.com/a?b=1", "https://files.example.com/a?b=1")]
    [InlineData(Files, "https://evil.example.com/a", null)]
    [InlineData(Files, "http://files.example.com/a", null)]
    [InlineData(Files, "https://files.example.com:444/a", null)]
    [InlineData(Files, "https" + "://someone@files.example.com/a", null)]
    [InlineData(Files, "javascript:alert(1)", null)]
    [InlineData(Files, "/a", null)]
    [InlineData("/settings", "/settings/appearance", "/settings/appearance")]
    [InlineData("/settings", "//evil.example.com/", null)]
    [InlineData("/settings", "https://evil.example.com/", null)]
    [InlineData("/settings", "/sign-out", null)]
    [InlineData("/settings", "/", null)]
    public void Only_a_page_of_the_windows_own_origin_is_opened_again(string window, string page, string? shown) =>
        Assert.Equal(shown, new DeskFront("a", window, page).PageFor(window, "/"));
}
