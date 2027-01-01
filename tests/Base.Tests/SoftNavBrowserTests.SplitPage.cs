namespace Base.Tests;

/// <summary>A page whose split view fills the window is never scrolled as a whole (decision 1177): the columns scroll, the page does not.</summary>
public partial class SoftNavBrowserTests
{
    private const string PageOver = "String(document.scrollingElement.scrollHeight - innerHeight)";

    // something a person cannot see, low in a column or on the page: what is read out only is placed absolutely (.sr-only)
    private static string Below(string into) =>
        $"{{ const box = document.querySelector('{into}'), far = document.createElement('div'), unseen = document.createElement('span'); far.style.height = '3000px'; far.style.flex = 'none'; unseen.className = 'sr-only'; unseen.textContent = 'x'; box.append(far, unseen); }}";

    [Theory]
    [InlineData("/base/catalog/mail-split?m=3", 2000, 1010)]
    [InlineData("/base/catalog/mail-split?m=3&below=1", 1440, 900)]
    public async Task A_page_filled_by_its_split_view_cannot_be_scrolled_as_a_whole(string path, int width, int height)
    {
        await using var page = await Page.OpenAsync(role: "admin", bar: false);
        await page.WidthAsync(width, height);
        await page.LoadAsync(path, width);
        Assert.Equal("0", await page.TextAsync(PageOver));

        // in a column: it scrolls with the column and does not make the page higher
        await page.RunAsync(Below(".split-entry .split-scroll"));
        Assert.Equal("0", await page.TextAsync(PageOver));
        Assert.True(await page.IsAsync("(() => { const s = document.querySelector('.split-entry .split-scroll'); return s.scrollHeight > s.clientHeight + 1000; })()"), "the column scrolls");
        await page.RunAsync("document.querySelector('.split-entry .split-scroll .sr-only:last-child').scrollIntoView()");
        Assert.Equal("0", await page.TextAsync("String(Math.round(scrollY))"));

        // anywhere else on the page: held by the shell
        await page.RunAsync(Below(".shell-main > .page"));
        await page.RunAsync("scrollTo(0, 500)");
        Assert.Equal("0", await page.TextAsync("String(Math.round(scrollY))"));
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task In_a_low_window_the_page_of_a_split_view_still_scrolls_to_what_does_not_fit()
    {
        await using var page = await Page.OpenAsync(role: "admin", bar: false);
        await page.WidthAsync(1440, 300);
        await page.LoadAsync("/base/catalog/mail-split?m=3", 1440);
        await page.RunAsync(Below(".shell-main > .page"));
        await page.RunAsync("scrollTo(0, 200)");
        Assert.Equal("200", await page.TextAsync("String(Math.round(scrollY))"));
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task A_page_longer_than_its_window_still_scrolls_beside_the_split_view()
    {
        await using var page = await Page.OpenAsync(role: "admin", bar: false);
        // narrow: the entry is an ordinary page
        await page.WidthAsync(900, 600);
        await page.LoadAsync("/base/catalog/mail-split?m=3&long=1", 900);
        await page.RunAsync("scrollTo(0, 300)");
        Assert.Equal("300", await page.TextAsync("String(Math.round(scrollY))"));
        // a page without a split view, wide
        await page.WidthAsync(1440, 600);
        await page.LoadAsync("/base/catalog", 1440);
        await page.RunAsync("scrollTo(0, 300)");
        Assert.Equal("300", await page.TextAsync("String(Math.round(scrollY))"));
    }
}
