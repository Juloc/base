using System.Text.Json.Nodes;

namespace Base.Tests;

/// <summary>
/// The pointer's menu outside of a table (PointerMenu.js): the right click, the menu key and a long press on a tile, a line of a tree and the empty room, the menu of several chosen entries, and the browser's own menu in a field.
/// </summary>
public partial class SoftNavBrowserTests
{
    // the lines of the list that is open
    private const string Open = "[...document.querySelectorAll('details.menu-wrap[open] > .menu')].length";
    private const string Lines = "[...document.querySelectorAll('details.menu-wrap[open] > .menu .menu-item')].map(e => e.getAttribute('value') ?? e.getAttribute('href') ?? '').join()";

    // a right click on the middle of the element; true when the page took it (the browser's menu would not show)
    private static string RightClick(string selector) =>
        $"(() => {{ const t = document.querySelector('{selector}'); t.scrollIntoView({{ block: 'center' }}); const r = t.getBoundingClientRect(); return !t.dispatchEvent(new MouseEvent('contextmenu', {{ bubbles: true, cancelable: true, clientX: r.left + r.width / 2, clientY: r.top + r.height / 2 }})); }})()";

    [Fact]
    public async Task A_right_click_on_a_tile_and_on_a_line_of_a_tree_opens_its_menu_and_Escape_or_a_click_beside_closes_it()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(1280, 800);
        foreach (var (example, target) in new[] { ("folder-as-tiles-and-as-names", ".etile > a"), ("places-as-a-tree", ".side-tree .nav-item") })
        {
            await page.LoadAsync("/base/catalog?only=" + example, 1280);
            await page.UntilAsync("window.basePointerMenu === true");
            Assert.True(await page.IsAsync(RightClick(target)));
            await page.UntilAsync(Open + " === 1");
            await page.RunAsync("document.activeElement.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }))");
            await page.UntilAsync(Open + " === 0");
            Assert.True(await page.IsAsync(RightClick(target)));
            await page.UntilAsync(Open + " === 1");
            await page.PressBesideAsync();
            await page.UntilAsync(Open + " === 0");
        }
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task The_menu_key_opens_it_and_a_field_and_marked_words_keep_the_browsers_menu()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(1280, 800);
        await page.LoadAsync("/base/catalog?only=folder-as-tiles-and-as-names", 1280);
        await page.UntilAsync("window.basePointerMenu === true");
        await page.RunAsync("document.querySelector('.etile > a').focus(); document.activeElement.dispatchEvent(new KeyboardEvent('keydown', { key: 'F10', shiftKey: true, bubbles: true, cancelable: true }))");
        await page.UntilAsync(Open + " === 1");
        await page.PressBesideAsync();
        await page.UntilAsync(Open + " === 0");
        await page.RunAsync("document.querySelector('.etile').append(Object.assign(document.createElement('input'), { id: 'typing' }))");
        Assert.False(await page.IsAsync(RightClick("#typing")));
        await page.RunAsync("getSelection().selectAllChildren(document.querySelector('.etile .fname-text'))");
        Assert.False(await page.IsAsync(RightClick(".etile .fname-text")));
    }

    [Fact]
    public async Task On_one_of_several_chosen_entries_the_menu_holds_the_keys_of_the_selection()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(1280, 800);
        await page.LoadAsync("/base/catalog?only=folder-as-tiles-and-as-names", 1280);
        await page.UntilAsync("window.basePointerMenu === true");
        await page.RunAsync("[...document.querySelectorAll('.etile > .t-check')].slice(0, 2).forEach((b) => { b.checked = true; })");
        Assert.True(await page.IsAsync(RightClick(".etile > a")));
        await page.UntilAsync(Open + " === 1");
        Assert.Equal("zip", await page.TextAsync(Lines));
    }

    [Fact]
    public async Task The_empty_room_has_the_menu_of_the_page()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(1280, 800);
        await page.LoadAsync("/base/catalog?only=menu-of-the-empty-room", 1280);
        await page.UntilAsync("window.basePointerMenu === true");
        Assert.True(await page.IsAsync(RightClick(".shell-main")));
        await page.UntilAsync(Open + " === 1");
        Assert.Equal("/base/catalog", await page.TextAsync(Lines));
    }

    [Fact]
    public async Task A_long_press_on_a_tile_opens_its_menu_and_the_release_follows_no_link()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(390, 844);
        await page.TouchAsync();
        await page.LoadAsync("/base/catalog?only=folder-as-tiles-and-as-names", 390);
        await page.UntilAsync("window.basePointerMenu === true");
        await page.MarkAsync();
        await page.HoldAsync(".etile > a");
        await page.UntilAsync(Open + " === 1");
        Assert.True(await page.SameDocumentAsync());
    }

    private sealed partial class Page
    {
        /// <summary>A real press of the mouse near the corner of the window, where nothing lies.</summary>
        public async Task PressBesideAsync()
        {
            foreach (var type in new[] { "mousePressed", "mouseReleased" })
                await SendAsync("Input.dispatchMouseEvent", new JsonObject { ["type"] = type, ["x"] = 4, ["y"] = 700, ["button"] = "left", ["clickCount"] = 1 });
        }

        /// <summary>A finger that stays on the middle of the element for 700 ms and lifts.</summary>
        public async Task HoldAsync(string selector)
        {
            var at = await TextAsync($"(() => {{ const t = document.querySelector('{selector}'); t.scrollIntoView({{ block: 'center' }}); const r = t.getBoundingClientRect(); return Math.round(r.left + r.width / 2) + ' ' + Math.round(r.top + r.height / 2); }})()");
            var point = at.Split(' ').Select(int.Parse).ToArray();
            await Task.Delay(300, Ct);          // the scroll of scrollIntoView is told a frame later; a press during it is a scroll
            await SendAsync("Input.dispatchTouchEvent", new JsonObject { ["type"] = "touchStart", ["touchPoints"] = new JsonArray(new JsonObject { ["x"] = point[0], ["y"] = point[1] }) });
            await Task.Delay(700, Ct);
            await SendAsync("Input.dispatchTouchEvent", new JsonObject { ["type"] = "touchEnd", ["touchPoints"] = new JsonArray() });
        }
    }
}
