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

    [Fact]
    public async Task Several_are_ticked_by_keyboard_count_only_once_applied_and_a_bank_ticks_its_accounts()
    {
        await using var page = await Page.OpenAsync();
        await page.LoadAsync("/base/catalog?only=pick-field--several&bare=1", 1280);
        const string open = "document.querySelector('.pf-win').open";
        const string sent = "[...document.querySelectorAll('input[name=budget_accounts]:checked')].map(b => b.value).join()";
        const string field = "[...document.querySelectorAll('.pf-now > :not([hidden]):not([data-pf-gone])')].map(s => s.textContent.trim()).join('|')";
        var before = await page.TextAsync(sent);
        Assert.Equal("everyday,closed,buffer,trip", before);
        var shown = await page.TextAsync(field);

        // Enter opens, what is typed narrows, Enter ticks the first hit and keeps the window; closing without "apply" takes it back
        await page.RunAsync("document.querySelector('.pf-key').focus()");
        await page.KeyAsync("Enter", 13, "\r");
        await page.UntilAsync(open);
        await page.TypeAsync("bills");
        await page.KeyAsync("Enter", 13, "\r");
        await page.UntilAsync($"{open} && document.querySelector('input[value=bills]').checked && document.querySelector('[data-pf-count]').textContent === '5'");
        await page.KeyAsync("Escape", 27);                  // the first one empties the search, as in every search field
        await page.KeyAsync("Escape", 27);
        await page.UntilAsync($"!{open} && {sent} === '{before}'");
        Assert.Equal(shown, await page.TextAsync(field));

        // clear all, then the box of a bank ticks its accounts; applied, the field shows them
        await page.ClickAsync(".pf-key");
        await page.ClickAsync("[data-pf-clear]");
        await page.UntilAsync($"{sent} === '' && document.querySelector('[data-pf-count]').hidden && document.querySelector('[data-pf-none]').textContent === 'All accounts' && !document.querySelector('[data-pf-none]').hidden");
        await page.ClickAsync(".ck-all input");
        await page.UntilAsync($"{sent} === 'everyday,bills,travel_card'");
        await page.ClickAsync("[data-pf-apply]");
        await page.UntilAsync($"!{open}");
        Assert.Equal("Everyday account|Bills|Travel card", await page.TextAsync(field));
        // the accounts have no plate of their own: the field shows their bank's
        Assert.Equal("true", await page.TextAsync("String([...document.querySelectorAll('.pf-one > :first-child')].every(s => s.innerHTML === document.querySelector('.ck-item details > summary > :first-child').innerHTML))"));
        page.AssertQuiet();
    }

    [Fact]
    public async Task A_new_one_made_over_the_window_of_several_is_ticked_and_nothing_ticked_before_is_lost()
    {
        await using var page = await Page.OpenAsync();
        await page.LoadAsync("/base/catalog?only=pick-field--several&bare=1", 390);
        const string sent = "[...document.querySelectorAll('input[name=budget_accounts]:checked')].map(b => b.value).join()";
        await page.ClickAsync(".pf-key");
        await page.ClickAsync(".ck-list input[value=cash]");
        await page.ClickAsync(".pf-new");
        await page.UntilAsync("document.querySelector('#pick-new-pf input[name=name]')");
        await page.RunAsync("document.querySelector('#pick-new-pf input[name=name]').value = 'Made here'; document.querySelector('[form=pick-new-pf]').click()");
        await page.UntilAsync($"{sent} === 'everyday,closed,buffer,trip,cash,new' && document.querySelector('[data-pf-count]').textContent === '6' && document.querySelector('.pf-win').open");
        await page.ClickAsync("[data-pf-apply]");
        await page.UntilAsync("document.querySelector('.pf-more').textContent === '+3'");
        page.AssertQuiet();
    }

    [Fact]
    public async Task On_a_low_window_the_list_of_several_scrolls_and_the_key_new_stays_in_sight()
    {
        await using var page = await Page.OpenAsync();
        await page.LoadAsync("/base/catalog?only=pick-field--several&bare=1", 390);
        await page.SizeAsync(390, 560);
        await page.ClickAsync(".pf-key");
        await page.UntilAsync("(() => { const w = document.querySelector('.pf-win'), l = w.querySelector('.ck-list'), n = w.querySelector('.pf-new').getBoundingClientRect(), f = w.querySelector('.sheet-foot').getBoundingClientRect(); return l.scrollHeight > l.clientHeight && n.top >= l.getBoundingClientRect().bottom && n.bottom <= f.top + 1; })()");
        page.AssertQuiet();
    }

    [Fact]
    public async Task A_long_name_beside_a_figure_stays_whole_and_the_figure_goes_behind_the_second_line()
    {
        await using var page = await Page.OpenAsync();
        await page.LoadAsync("/base/catalog?only=pick-field--several&bare=1", 390);
        await page.ClickAsync(".pf-key");
        const string row = "document.querySelector('input[value=everyday]').closest('.ck-row')";
        await page.RunAsync($$"""
            { const name = {{row}}.querySelector('.pf-name');
              name.children[0].textContent = 'Gemeinschaftskonto'; name.children[1].textContent = '1.284,05 €';
              const sub = document.createElement('span'); sub.className = 'pf-sub'; sub.textContent = 'ING …3417'; name.append(sub);
              name.style.flex = '0 0 170px'; }
            """);
        const string lines = $"{row}.querySelector('.pf-name > span').getClientRects().length";
        const string top = $"{row}.querySelector('.pf-end').getBoundingClientRect().top";
        const string detail = $"{row}.querySelector('.pf-sub').getBoundingClientRect().top";
        await page.UntilAsync($"{lines} === 1 && Math.abs({top} - {detail}) < 8");
        await page.RunAsync($"{row}.querySelector('.pf-name').style.flex = '0 0 260px'");
        await page.UntilAsync($"{lines} === 1 && {detail} - {top} > 12");
        page.AssertQuiet();
    }

    private sealed partial class Page
    {
        public async Task KeyAsync(string key, int code, string text = "")
        {
            await SendAsync("Input.dispatchKeyEvent", new JsonObject { ["type"] = "keyDown", ["key"] = key, ["windowsVirtualKeyCode"] = code, ["text"] = text });
            await SendAsync("Input.dispatchKeyEvent", new JsonObject { ["type"] = "keyUp", ["key"] = key, ["windowsVirtualKeyCode"] = code });
        }

        public Task SizeAsync(int width, int height) => SendAsync("Emulation.setDeviceMetricsOverride", new JsonObject { ["width"] = width, ["height"] = height, ["deviceScaleFactor"] = 1, ["mobile"] = false });

        public Task TypeAsync(string text) => SendAsync("Input.insertText", new JsonObject { ["text"] = text });
    }
}
