namespace Base.Tests;

/// <summary>The same actions at every width (decision 1091), in a real browser: what a page shows loaded at a width is what it shows after being made that wide without a reload.</summary>
public partial class SoftNavBrowserTests
{
    private const string ManyActions = "/base/catalog/delete-bar?others=4&long=1&job=1";

    // what a person can reach: the keys on show and the lines of a "⋮" whose key is on show (a line the stylesheet hides because it is a key counts as none), by their words
    private const string Actions = "(() => { const on = (e) => e.getClientRects().length > 0; const all = (s) => [...document.querySelectorAll(s)];" +
        " const drawn = (e) => getComputedStyle(e).display !== 'none'; const acts = '.btn, b-jobkey, .bar-del-form'; let found = all('.shell-head .top-keys > :is(' + acts + '), .shell-head .top-acts > :is(' + acts + '), .actions-dock .dock-acts > :is(' + acts + ')').filter((e) => on(e) && !e.matches('.page-more-btn'));" +
        " const lines = (m) => all(m + ' > .menu-item, ' + m + ' > b-jobkey, ' + m + ' > form .menu-item, ' + m + ' > .del-line > *').filter(drawn);" +
        " if (all('.shell-head > .head-more').some(on)) found = found.concat(lines('.head-more-menu'));" +
        " if (all('.actions-dock .page-more-btn').some(on)) found = found.concat(lines('.actions-dock .act-menu'));" +
        " return found.filter((e) => !e.matches('.top-ai')).map((e) => (e.getAttribute('data-name') ?? e.getAttribute('aria-label') ?? (e.querySelector('.act-label, .grow') ?? e).textContent).replace(/\\s+/g, ' ').trim()).join(' | '); })()";

    // the bar of a phone: nothing stands past its edges, and every key is shown or has a line, never both
    private const string Fits = "(() => { const h = document.querySelector('.shell-head'), r = h.getBoundingClientRect(); return [...h.querySelectorAll(':scope > :not(.menu), :scope > * > .btn')].every((e) => { const b = e.getBoundingClientRect(); return b.width === 0 || (b.left >= r.left - 0.5 && b.right <= r.right + 0.5); }) && document.documentElement.scrollWidth <= innerWidth; })()";

    private static string Set(string actions) => string.Join(" | ", actions.Split(" | ").Order(StringComparer.Ordinal));

    [Fact]
    public async Task Every_width_shows_the_same_actions_and_a_changed_width_equals_a_fresh_load()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        var fresh = new Dictionary<int, string>();
        var keys = new Dictionary<int, long>();
        foreach (var width in new[] { 320, 360, 390, 430, 600, 899, 1440 })
        {
            await page.WidthAsync(width);
            await page.LoadAsync(ManyActions, width);
            fresh[width] = await page.TextAsync(Actions);
            Assert.Equal(6, fresh[width].Split(" | ").Length);      // four actions, the job's key and Delete: as keys and lines together, at every width
            Assert.Equal(6, fresh[width].Split(" | ").Distinct().Count());
            if (width >= 900) continue;
            Assert.True(await page.IsAsync(Fits), $"cut at {width}");
            keys[width] = long.Parse(await page.TextAsync("String([...document.querySelectorAll('.shell-head .top-keys > *')].filter((e) => e.getClientRects().length > 0).length)"), System.Globalization.CultureInfo.InvariantCulture);
        }
        foreach (var width in new[] { 320, 360, 390, 430, 600, 899 }) Assert.Equal(Set(fresh[1440]), Set(fresh[width]));
        Assert.True(keys[899] > keys[320], $"a wider bar shows more keys: {keys[320]} at 320, {keys[899]} at 899");
        // loaded wide, made a phone without a reload, and back
        var back = fresh[1440];
        await page.WidthAsync(390);
        await page.UntilAsync($"{Actions} === '{fresh[390]}'");
        await page.WidthAsync(1440);
        await page.UntilAsync($"{Actions} === '{back}'");
        page.AssertNoScriptError();
    }
}
