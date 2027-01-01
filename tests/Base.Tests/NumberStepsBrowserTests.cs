namespace Base.Tests;

/// <summary>A number with a minus and a plus key (decision 1184): a press steps by one, holding goes on, the limits hold, the field can be typed.</summary>
public partial class SoftNavBrowserTests
{
    [Fact]
    public async Task A_number_field_is_stepped_by_its_keys_held_down_and_keeps_its_limits()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(390, 844);
        await page.LoadAsync("/base/catalog?group=forms", 390);
        await page.UntilAsync("document.querySelector('.num-steps input[name=count]')");
        const string Field = "document.querySelector('.num-steps input[name=count]')";
        const string Key = "document.querySelector('.num-steps input[name=count]').parentElement.querySelector('button[data-by=\"{0}\"]')";
        string More = Key.Replace("{0}", "1"), Less = Key.Replace("{0}", "-1");

        await page.RunAsync($"{More}.click()");
        Assert.Equal("3", await page.TextAsync($"{Field}.value"));
        await page.RunAsync($"{Less}.click(); {Less}.click(); {Less}.click()");
        Assert.Equal("1", await page.TextAsync($"{Field}.value"));

        await page.RunAsync($"{More}.dispatchEvent(new PointerEvent('pointerdown', {{ bubbles: true, button: 0 }}))");
        await page.UntilAsync($"+{Field}.value > 5");
        await page.RunAsync($"{More}.dispatchEvent(new PointerEvent('pointerup', {{ bubbles: true }}))");
        var at = await page.TextAsync($"{Field}.value");
        await Task.Delay(400, TestContext.Current.CancellationToken);
        Assert.Equal(at, await page.TextAsync($"{Field}.value"));
        // the click that ends the long press is no step more; a finger that scrolls (down, then cancelled) is none at all
        await page.RunAsync($"{More}.dispatchEvent(new MouseEvent('click', {{ bubbles: true, detail: 1 }}))");
        Assert.Equal(at, await page.TextAsync($"{Field}.value"));
        await page.RunAsync($"{More}.dispatchEvent(new PointerEvent('pointerdown', {{ bubbles: true, button: 0 }})); {More}.dispatchEvent(new PointerEvent('pointercancel', {{ bubbles: true }}))");
        Assert.Equal(at, await page.TextAsync($"{Field}.value"));

        Assert.True(await page.IsAsync($"{More}.getBoundingClientRect().width >= 44 && {More}.getBoundingClientRect().height >= 44"));
        page.AssertNoScriptError();
    }
}
