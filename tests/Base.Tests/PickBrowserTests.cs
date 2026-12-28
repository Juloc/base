using System.Text.Json.Nodes;

namespace Base.Tests;

/// <summary>The choice window in a real browser (decision 1102), on the catalogue's tree example; the browser and the app are those of <see cref="SoftNavBrowserTests"/>.</summary>
public partial class SoftNavBrowserTests
{
    [Fact]
    public async Task The_choice_window_opens_searches_and_chooses_by_keyboard_and_takes_in_what_was_made_over_it()
    {
        await using var page = await Page.OpenAsync();
        await page.LoadAsync("/base/catalog?only=pick-field--a-tree&bare=1", 1280);
        const string chosen = "document.querySelector('input[name=category]:checked')?.value";
        const string open = "document.querySelector('.pf-win').open";

        // two presses and no mouse: Enter on the field opens, what is typed narrows, Enter takes the first hit
        await page.RunAsync("document.querySelector('.pf-key').focus()");
        await page.KeyAsync("Enter", 13, "\r");
        await page.UntilAsync(open);
        await page.TypeAsync("brea");
        await page.UntilAsync("document.querySelector('.pf-row[data-id=bread]').checkVisibility() && !document.querySelector('.pf-row[data-id=rent]').checkVisibility()");
        await page.KeyAsync("Enter", 13, "\r");
        await page.UntilAsync($"!{open} && {chosen} === 'bread'");
        Assert.Equal("Bread Groceries", await page.TextAsync("[...document.querySelectorAll('.pf-now .pf-name > span')].map(s => s.textContent).join(' ')"));

        // a new one is made in the dialog page laid over the window; the rows are read anew and it is chosen
        await page.ClickAsync(".pf-key");
        await page.ClickAsync(".pf-new");
        await page.UntilAsync("document.querySelector('#pick-new-pf input[name=name]')");
        await page.RunAsync("document.querySelector('#pick-new-pf input[name=name]').value = 'Made here'; document.querySelector('[form=pick-new-pf]').click()");
        await page.UntilAsync($"{chosen} === 'new' && document.querySelector('.pf-now').textContent.includes('Newly added')");
        page.AssertQuiet();
    }

    private sealed partial class Page
    {
        public async Task KeyAsync(string key, int code, string text = "")
        {
            await SendAsync("Input.dispatchKeyEvent", new JsonObject { ["type"] = "keyDown", ["key"] = key, ["windowsVirtualKeyCode"] = code, ["text"] = text });
            await SendAsync("Input.dispatchKeyEvent", new JsonObject { ["type"] = "keyUp", ["key"] = key, ["windowsVirtualKeyCode"] = code });
        }

        public Task TypeAsync(string text) => SendAsync("Input.insertText", new JsonObject { ["text"] = text });
    }
}
