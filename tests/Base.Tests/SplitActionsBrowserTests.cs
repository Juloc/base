namespace Base.Tests;

/// <summary>The keys of a row in a real browser (decision 1178): seen with a mouse on the row, not seen at rest, none on a touch device, and one press posts the row's own form.</summary>
public partial class SoftNavBrowserTests
{
    private const string Keys = "getComputedStyle(document.querySelector('#row-a1 .split-acts'))";

    [Fact]
    public async Task The_keys_of_a_row_show_under_the_mouse_and_a_press_posts_the_rows_form()
    {
        await using var page = await Page.OpenAsync(role: "admin", mouse: true);
        await page.WidthAsync(1280, 800);
        await page.LoadAsync("/base/catalog?only=actions-of-a-row-in-a-list", 1280);
        Assert.Equal("0", await page.TextAsync(Keys + ".opacity"));
        await page.MouseOverAsync("#row-a1");
        Assert.Equal("1", await page.TextAsync(Keys + ".opacity"));
        await page.RunAsync("document.querySelector('#row-a1 .split-acts button[value=archive]').click()");
        await page.UntilAsync("location.search.includes('did=archive') && location.search.includes('rows=a1')");
    }

    [Fact]
    public async Task The_code_of_a_row_is_copied_by_one_press_and_the_row_stays_closed()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(390, 844);
        await page.TouchAsync();
        await page.LoadAsync("/base/catalog?only=actions-of-a-row-in-a-list", 390);
        await page.UntilAsync("customElements.get('b-copy') !== undefined");
        await page.RunAsync("navigator.clipboard.writeText = (t) => { window.copied = t; return Promise.resolve(); }");
        // what lies at the middle of the code is the key, not the row's link
        await page.RunAsync("const c = document.querySelector('#row-a4 > .split-code'); c.scrollIntoView({ block: 'center' }); const r = c.getBoundingClientRect(); document.elementFromPoint(r.left + 12, r.top + r.height / 2).click()");
        await page.UntilAsync("window.copied === '482 913'");
        Assert.True(await page.IsAsync("location.search.includes('only=') && !location.hash"));
    }

    [Fact]
    public async Task A_touch_device_shows_no_keys()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(390, 844);
        await page.TouchAsync();
        await page.LoadAsync("/base/catalog?only=actions-of-a-row-in-a-list", 390);
        Assert.Equal("none", await page.TextAsync(Keys + ".display"));
    }

    private sealed partial class Page
    {
        /// <summary>The pointer of a mouse moved onto the element's left part.</summary>
        public async Task MouseOverAsync(string selector)
        {
            var at = (await TextAsync($"(() => {{ const t = document.querySelector('{selector}'); t.scrollIntoView({{ block: 'center' }}); const r = t.getBoundingClientRect(); return Math.round(r.left + 20) + ' ' + Math.round(r.top + r.height / 2); }})()")).Split(' ').Select(int.Parse).ToArray();
            await SendAsync("Input.dispatchMouseEvent", new System.Text.Json.Nodes.JsonObject { ["type"] = "mouseMoved", ["x"] = at[0], ["y"] = at[1] });
        }
    }
}
