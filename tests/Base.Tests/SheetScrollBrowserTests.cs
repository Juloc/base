namespace Base.Tests;

/// <summary>A dialog card opened as a page of its own scrolls with the page, by finger and by wheel; the dialog over a page still keeps the page behind it still (decision 1183).</summary>
public partial class SoftNavBrowserTests
{
    [Fact]
    public async Task A_dialog_card_as_a_page_longer_than_the_screen_is_scrolled_by_finger_and_by_wheel()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.TouchAsync();
        await page.WidthAsync(390, 844);
        await page.LoadAsync("/base/catalog/dialog", 390);
        await page.UntilAsync("document.querySelector('dialog.sheet.as-page > .sheet-body') && document.documentElement.scrollHeight > innerHeight + 300");

        await page.SwipeAsync(195, 600, 0, -300, slow: true);
        await page.UntilAsync("scrollY > 0");

        await page.RunAsync("scrollTo(0, 0)");
        await page.UntilAsync("scrollY === 0");
        await page.WheelAsync(195, 500, 300);
        await page.UntilAsync("scrollY > 0");
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task A_dialog_over_a_page_keeps_the_page_behind_it_still()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.TouchAsync();
        await page.WidthAsync(390, 844);
        await page.LoadAsync("/base/catalog/dialog?over=1", 390);
        await page.UntilAsync("document.querySelector('dialog.sheet[open]:not(.as-page) > .sheet-body')");
        await page.RunAsync("document.body.style.minHeight = '3000px'");
        await Task.Delay(700, TestContext.Current.CancellationToken);          // the window rises

        const string Body = "document.querySelector('dialog.sheet[open] > .sheet-body')";
        // at its end already, so all that is left over would go to the page behind
        await page.RunAsync($"{Body}.scrollTop = 1e6");
        await page.SwipeAsync(195, 600, 0, -300, slow: true);
        await page.WheelAsync(195, 500, 600);
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Assert.Equal("0", await page.TextAsync("String(scrollY)"));
        page.AssertNoScriptError();
    }
}
