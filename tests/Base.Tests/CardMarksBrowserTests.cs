using System.Text.Json.Nodes;

namespace Base.Tests;

/// <summary>Marking task cards (CardMarks, decision 1167) in a real browser: Ctrl and Shift, the long press, Escape, the keyboard and the right click, on the catalogue's board.</summary>
public partial class SoftNavBrowserTests
{
    private const string Marked = "[...document.querySelectorAll('.tick-cell > input[type=checkbox][form]')].map((b) => b.checked ? '1' : '0').join('')";
    private const string CardBoxes = ".cboard .tick-cell > input[form] ~ .tick-main";

    // the catalogue draws an example once for every style of forms, and its frame takes no press: the test takes the first board out of it
    private const string OneBoard = "(() => { const frame = [...document.querySelectorAll('.cboard-frame')].find((b) => b.getClientRects().length); const box = document.createElement('div'); box.append(frame.parentElement.querySelector('b-cardmarks'), frame); document.querySelector('main').replaceChildren(box); })()";

    [Fact]
    public async Task Task_cards_are_marked_with_the_mouse_a_long_press_and_the_keyboard()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        // under 900 px the catalogue's board has its height (from there on a board fills a window of its own)
        await page.WidthAsync(800, 900);
        await page.LoadAsync("/base/catalog?only=a-board-of-task-cards", 800);
        await page.UntilAsync("!!customElements.get('b-cardmarks')");
        await page.RunAsync(OneBoard);
        var cards = int.Parse(await page.TextAsync($"String(document.querySelectorAll('{CardBoxes}').length)"), System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(5, cards);

        await page.PressAsync(CardBoxes, 0, modifiers: 2);
        Assert.Equal("10000", await page.TextAsync(Marked));
        await page.PressAsync(CardBoxes, 2, modifiers: 8);        // Shift takes the range
        Assert.Equal("11100", await page.TextAsync(Marked));
        await page.PressAsync(CardBoxes, 4);                      // while something is marked a plain click marks, it opens nothing
        Assert.Equal("11101", await page.TextAsync(Marked));
        Assert.True(await page.IsAsync("document.documentElement.hasAttribute('data-marking') && location.pathname === '/base/catalog'"));
        // the box stands where the round done key was
        Assert.True(await page.IsAsync("[...document.querySelectorAll('.tick-cell > input[form] ~ * .tick-button')].every((b) => !b.getClientRects().length)"));
        await page.KeyAsync("Escape", 27);
        Assert.Equal("00000", await page.TextAsync(Marked));
        Assert.False(await page.IsAsync("document.documentElement.hasAttribute('data-marking')"));

        // a right click has the card's own list, which starts the marking
        await page.PressAsync(CardBoxes, 1, button: "right");
        await page.UntilAsync("!!document.querySelector('.t-bulk-menu .menu-item')");
        await page.RunAsync("document.querySelector('.t-bulk-menu .menu-item').click()");
        Assert.Equal("01000", await page.TextAsync(Marked));
        await page.RunAsync("document.querySelectorAll('.tick-cell > input[type=checkbox][form]')[3].focus()");
        await page.KeyAsync(" ", 32, " ");
        Assert.Equal("01010", await page.TextAsync(Marked));
        await page.KeyAsync("Escape", 27);

        // a phone: a long press marks, then a tap does
        await page.WidthAsync(390, 900);
        await page.LoadAsync("/base/catalog?only=a-board-of-task-cards", 390);
        await page.UntilAsync("!!customElements.get('b-cardmarks')");
        await page.RunAsync(OneBoard);
        await page.TouchAsync(CardBoxes, 1, 700);
        await page.UntilAsync($"{Marked} === '01000'");
        await page.TouchAsync(CardBoxes, 2, 60);
        await page.UntilAsync($"{Marked} === '01100'");
        page.AssertNoScriptError();
    }

    private sealed partial class Page
    {
        private async Task<(double X, double Y)> CentreAsync(string selector, int nth)
        {
            var at = await TextAsync($"(() => {{ const e = document.querySelectorAll('{selector}')[{nth}]; e.scrollIntoView({{ block: 'center' }}); const r = e.getBoundingClientRect(); return JSON.stringify([r.x + r.width / 2, r.y + r.height / 2]); }})()");
            var p = JsonNode.Parse(at)!.AsArray();
            return ((double)p[0]!, (double)p[1]!);
        }

        public async Task PressAsync(string selector, int nth, int modifiers = 0, string button = "left")
        {
            var (x, y) = await CentreAsync(selector, nth);
            foreach (var type in new[] { "mousePressed", "mouseReleased" })
                await SendAsync("Input.dispatchMouseEvent", new JsonObject { ["type"] = type, ["x"] = x, ["y"] = y, ["button"] = button, ["buttons"] = type == "mouseReleased" ? 0 : button == "right" ? 2 : 1, ["clickCount"] = 1, ["modifiers"] = modifiers });
        }

        public async Task TouchAsync(string selector, int nth, int milliseconds)
        {
            var (x, y) = await CentreAsync(selector, nth);
            await SendAsync("Emulation.setTouchEmulationEnabled", new JsonObject { ["enabled"] = true });
            await SendAsync("Input.dispatchTouchEvent", new JsonObject { ["type"] = "touchStart", ["touchPoints"] = new JsonArray(new JsonObject { ["x"] = x, ["y"] = y }) });
            await Task.Delay(milliseconds, Ct);
            await SendAsync("Input.dispatchTouchEvent", new JsonObject { ["type"] = "touchEnd", ["touchPoints"] = new JsonArray() });
        }
    }
}
