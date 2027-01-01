namespace Base.Tests;

/// <summary>The one right click (decision 1179): a row's named actions, a table row, a tile and a card with a "⋯" open their list at the pointer; fields and links held with Shift keep the browser's menu.</summary>
public partial class SoftNavBrowserTests
{
    private const string OpenLists = "document.querySelectorAll('details.menu-wrap[open] > .menu').length";
    private const string OpenLines = "[...document.querySelectorAll('details.menu-wrap[open] > .menu .menu-item')].map(e => e.getAttribute('value') ?? e.getAttribute('href') ?? '').join()";

    // a right click on the middle of the element; true when the page took it (the browser's menu would not show)
    private static string RightClick(string selector, bool shift = false) =>
        $"(() => {{ const t = document.querySelector('{selector}'); t.scrollIntoView({{ block: 'center' }}); const r = t.getBoundingClientRect(); return !t.dispatchEvent(new MouseEvent('contextmenu', {{ bubbles: true, cancelable: true, shiftKey: {(shift ? "true" : "false")}, clientX: r.left + r.width / 2, clientY: r.top + r.height / 2 }})); }})()";

    [Fact]
    public async Task A_right_click_on_a_row_of_a_list_a_table_a_tile_and_a_card_opens_its_own_list()
    {
        await using var page = await Page.OpenAsync(role: "admin", mouse: true);
        await page.WidthAsync(1280, 800);
        foreach (var (example, target, lines) in new[]
        {
            ("actions-of-a-row-in-a-list", "#row-a1 a.row", "read,star,archive,delete,move"),
            ("one-right-click", ".card:has(> .card-head > b-menu) p", "/base/catalog/mail-split?m=1,/base/catalog/mail-split?m=2"),
            ("explorer-table", "tr.t-row td.c-title", null),
            ("context-menu", "b-context a", null),
        })
        {
            await page.LoadAsync("/base/catalog?only=" + example, 1280);
            await page.UntilAsync("window.basePointerMenu === true");
            Assert.True(await page.IsAsync(RightClick(target)), example);
            await page.UntilAsync(OpenLists + " === 1");
            if (lines is not null) Assert.Equal(lines, await page.TextAsync(OpenLines));
        }
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task A_field_and_a_link_held_with_Shift_keep_the_browsers_menu()
    {
        await using var page = await Page.OpenAsync(role: "admin", mouse: true);
        await page.WidthAsync(1280, 800);
        await page.LoadAsync("/base/catalog?only=actions-of-a-row-in-a-list", 1280);
        await page.UntilAsync("window.basePointerMenu === true");
        Assert.False(await page.IsAsync(RightClick("#row-a1 a.row", shift: true)));
        await page.RunAsync("document.querySelector('#row-a1').append(Object.assign(document.createElement('input'), { id: 'typing' }))");
        Assert.False(await page.IsAsync(RightClick("#typing")));
        Assert.Equal("0", await page.TextAsync("String(" + OpenLists + ")"));
    }

    [Fact]
    public async Task A_long_press_on_a_row_opens_its_actions_and_follows_no_link()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(390, 844);
        await page.TouchAsync();
        await page.LoadAsync("/base/catalog?only=actions-of-a-row-in-a-list", 390);
        await page.UntilAsync("window.basePointerMenu === true");
        await page.HoldAsync("#row-a1 a.row");
        await page.UntilAsync(OpenLists + " === 1");
        Assert.True(await page.IsAsync("location.search.includes('only=')"));
    }

    private sealed partial class Page
    {
        /// <summary>A finger that stays on the middle of the element for 700 ms and lifts.</summary>
        public async Task HoldAsync(string selector)
        {
            var at = (await TextAsync($"(() => {{ const t = document.querySelector('{selector}'); t.scrollIntoView({{ block: 'center' }}); const r = t.getBoundingClientRect(); return Math.round(r.left + r.width / 2) + ' ' + Math.round(r.top + r.height / 2); }})()")).Split(' ').Select(int.Parse).ToArray();
            await Task.Delay(300, Ct);          // the scroll of scrollIntoView is told a frame later; a press during it is a scroll
            await SendAsync("Input.dispatchTouchEvent", new System.Text.Json.Nodes.JsonObject { ["type"] = "touchStart", ["touchPoints"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["x"] = at[0], ["y"] = at[1] }) });
            await Task.Delay(700, Ct);
            await SendAsync("Input.dispatchTouchEvent", new System.Text.Json.Nodes.JsonObject { ["type"] = "touchEnd", ["touchPoints"] = new System.Text.Json.Nodes.JsonArray() });
        }
    }
}
