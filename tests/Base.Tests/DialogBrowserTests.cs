using System.Text.Json.Nodes;

namespace Base.Tests;

/// <summary>
/// The one look of a dialog (decision 1121), measured in a real browser at a phone, a wider phone, a tablet and a computer: the catalogue's "Dialog: everything at once" and the dialogs of the start app
/// (<c>tools/dialog-measure.js</c>: one gap, no cut shadow, no sideways scroll, head and foot in the window, the foot in one line).
/// </summary>
public partial class SoftNavBrowserTests
{
    private static readonly string[] DialogPagesMeasured =
    [
        "/base/catalog/dialog", "/base/catalog/dialog?over=1", "/base/catalog/dialog?size=s&over=1", "/base/catalog/dialog?size=m&over=1", "/base/catalog/dialog?short=1&over=1&size=m", "/base/catalog/dialog?pick=1&over=1&size=s", "/base/catalog/dialog?pick=1&size=s",
        "/items/new", "/items/{id}/edit", "/people/new", "/base/catalog?sheet=1",
        "/base/catalog?group=choose-and-tidy|[data-pf-open]",      // the window to pick from (PickField, decision 1102), opened by its key
    ];

    [Fact]
    public async Task Every_dialog_has_one_gap_cuts_nothing_and_keeps_head_and_foot_at_every_width()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.SeedAsync();
        var id = await page.ItemIdAsync();
        var measure = File.ReadAllText(Repo.Path_("tools", "dialog-measure.js"));
        var faults = new List<string>();
        foreach (var (width, height) in new[] { (360, 740), (390, 844), (900, 700), (1440, 900) })
        {
            await page.WidthAsync(width, height);
            foreach (var entry in DialogPagesMeasured)
            {
                var (path, press) = entry.Split('|') is [var at, var key] ? (at, key) : (entry, null);
                await page.LoadAsync(path.Replace("{id}", id), width);
                if (press is not null) { await page.UntilAsync($"customElements.get('b-choose') && document.querySelector('{press}')"); await page.ClickAsync(press); }
                await page.UntilAsync("document.querySelector('dialog.sheet[open] > .sheet-body')");
                await Task.Delay(700, TestContext.Current.CancellationToken);          // the window rises
                if (Environment.GetEnvironmentVariable("DIALOG_EVAL") is { Length: > 0 } ask) TestContext.Current.TestOutputHelper!.WriteLine($"EVAL {width} {path}: " + await page.TextAsync(ask));
                var found = JsonNode.Parse(await page.TextAsync("JSON.stringify(" + measure.Replace("\r", "").TrimEnd().TrimEnd(';') + ")"))!.AsArray();
                faults.AddRange(found.Select(f => $"{width} {path}: {(string)f!["kind"]!}: {(string)f["text"]!}"));
                if (Environment.GetEnvironmentVariable("DIALOG_PICTURES") is { Length: > 0 } folder)
                    await page.PictureAsync(Path.Combine(folder, $"{width}-{path.Replace("{id}", "x").Replace('/', '_').Replace('?', '-').Replace('&', '-')}.png"));
            }
        }
        Assert.True(faults.Count == 0, faults.Count + " faults:\n" + string.Join('\n', faults.Take(60)));
        page.AssertNoScriptError();
    }

    // decision 1164: the rules of the window stand in a later layer than those of the filter's groups, and they took the scrolling and the foot away
    [Fact]
    public async Task The_filter_window_scrolls_in_itself_keeps_its_foot_in_sight_and_marks_the_group_one_is_at()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        foreach (var (width, height) in new[] { (390, 640), (1440, 560) })
        {
            await page.WidthAsync(width, height);
            await page.LoadAsync("/base/catalog?group=dialogs", width);
            await page.UntilAsync("customElements.get('b-filter') && document.querySelector('b-filter .filter-nav')");
            await page.RunAsync("document.querySelector(`a[href=\"#${document.querySelector('b-filter .filter-nav').closest('b-sheet').id}\"]`).click()");
            await page.UntilAsync("document.querySelector('b-filter .filter-main').clientHeight > 0");
            await Task.Delay(700, TestContext.Current.CancellationToken);          // the window rises
            Assert.True(await page.IsAsync("(() => { const m = document.querySelector('b-filter .filter-main'); return m.scrollHeight > m.clientHeight + 40; })()"), width + ": the groups do not scroll");
            Assert.True(await page.IsAsync("(() => { const f = document.querySelector('b-filter:has(.filter-nav) .filter-foot button[type=submit]'), r = f.getBoundingClientRect(); return r.height > 0 && r.bottom <= innerHeight && f.contains(document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2)); })()"), width + ": the key that applies the filter is out of sight");
            Assert.True(await page.IsAsync("document.querySelector('b-filter .filter-nav-item').getAttribute('aria-current') === 'true'"), width + ": another group than the first is marked");
            await page.RunAsync("{ const m = document.querySelector('b-filter .filter-main'); m.scrollTop = m.scrollHeight; }");
            await page.UntilAsync("document.querySelector('b-filter .filter-nav-item:last-child').getAttribute('aria-current') === 'true'");
            Assert.True(await page.IsAsync("(() => { const n = document.querySelector('b-filter .filter-nav').getBoundingClientRect(), r = document.querySelector('b-filter .filter-nav-item:last-child').getBoundingClientRect(); return r.left >= n.left - 1 && r.right <= n.right + 1; })()"), width + ": the marked group is out of sight");
            Assert.True(await page.IsAsync("[...document.querySelectorAll('b-filter:has(.filter-nav) .chip-pair > .chip-not')].every((x) => !x.checkVisibility())"), width + ": with and without are two chips");
        }
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task A_search_in_a_window_answers_in_the_window_and_Escape_closes_its_filter_sheet_first()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(1440, 900);
        await page.LoadAsync("/base/catalog?group=choose-and-tidy", 1440);
        await page.RunAsync("{ const a = document.createElement('a'); a.href = '/base/catalog/dialog?ask=1&size=w'; a.dataset.dialog = ''; document.querySelector('main').append(a); a.click(); }");
        await page.UntilAsync("document.querySelector('dialog[open] input[name=q]')");
        var under = await page.TextAsync("location.pathname");
        // the field somebody types in keeps the cursor and what was typed while the answer was on its way
        await page.RunAsync("{ const q = document.querySelector('dialog[open] input[name=q]'); q.focus(); q.value = 'alpha'; q.form.requestSubmit(); q.value = 'alphabet'; q.setSelectionRange(3, 3); }");
        await page.UntilAsync("document.querySelector('dialog[open] .sheet-body > .muted')?.textContent === 'alpha / a'");
        Assert.Equal("q alphabet 3", await page.TextAsync("document.activeElement.name + ' ' + document.activeElement.value + ' ' + document.activeElement.selectionStart"));
        // the sheet lies over the whole window; Escape closes it and leaves the window, the next Escape closes the window
        await page.RunAsync("document.querySelector('dialog[open] a[href=\"#ask-filter\"]').click()");
        await page.UntilAsync("document.querySelector('dialog[open] b-sheet[aria-modal]:popover-open')");
        await page.KeyAsync("Escape", 27);
        await page.UntilAsync("!document.querySelector('b-sheet[aria-modal]')");
        Assert.True(await page.IsAsync("!!document.querySelector('dialog[open] input[name=q]')"));
        // a filter of the sheet answers in the window too, and closes the sheet
        await page.RunAsync("document.querySelector('dialog[open] a[href=\"#ask-filter\"]').click()");
        await page.UntilAsync("document.querySelector('dialog[open] b-sheet[aria-modal]')");
        await page.RunAsync("{ const f = document.querySelector('dialog[open] b-sheet form'); f.elements.kind.value = 'b'; f.requestSubmit(); }");
        await page.UntilAsync("document.querySelector('dialog[open] .sheet-body > .muted')?.textContent === 'alpha / b' && !document.querySelector('b-sheet[aria-modal]')");
        Assert.Equal(under, await page.TextAsync("location.pathname"));
        // in a filled search field the browser itself takes the first Escape and empties the field; the next one closes the window
        await page.KeyAsync("Escape", 27);
        await page.UntilAsync("document.querySelector('dialog[open] input[name=q]')?.value === ''");
        await page.KeyAsync("Escape", 27);
        await page.UntilAsync("!document.querySelector('dialog[open]')");
        page.AssertNoScriptError();
    }

    [Theory]
    [InlineData(1440)]
    [InlineData(390)]
    public async Task A_press_in_a_row_of_a_window_leaves_the_row_where_it_was(int width)
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(width, 800);
        await page.LoadAsync("/base/catalog?group=choose-and-tidy", width);
        await page.RunAsync("{ const a = document.createElement('a'); a.href = '/base/catalog/dialog?rows=1&size=w'; a.dataset.dialog = ''; document.querySelector('main').append(a); a.click(); }");
        await page.UntilAsync("document.querySelectorAll('dialog[open] .sheet-body li').length === 40");
        await Task.Delay(700, TestContext.Current.CancellationToken);          // the window rises
        await page.RunAsync("window.__row = () => [...document.querySelectorAll('dialog[open] .sheet-body li')][29]; __row().scrollIntoView({ block: 'center' }); window.__top = __row().getBoundingClientRect().top; __row().querySelector('button').click()");
        await page.UntilAsync("__row()?.textContent.includes('pressed')");
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.True(await page.IsAsync("Math.abs(__row().getBoundingClientRect().top - __top) < 3"), await page.TextAsync("'' + (__row().getBoundingClientRect().top - __top)"));
        Assert.True(await page.IsAsync("document.querySelector('dialog[open]').contains(document.activeElement)"));
        // a look at one entry in the same window and back: the row again
        await page.RunAsync("__row().querySelector('a[href*=one]').click()");
        await page.UntilAsync("document.querySelectorAll('dialog[open] .sheet-body li').length === 0 && document.querySelector('dialog[open] .sheet-body a')");
        await page.RunAsync("document.querySelector('dialog[open] .sheet-body a').click()");
        await page.UntilAsync("document.querySelectorAll('dialog[open] .sheet-body li').length === 40");
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.True(await page.IsAsync("Math.abs(__row().getBoundingClientRect().top - __top) < 3"), "back: " + await page.TextAsync("'' + (__row().getBoundingClientRect().top - __top)"));
        page.AssertNoScriptError();
    }
}
