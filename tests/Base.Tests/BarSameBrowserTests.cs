namespace Base.Tests;

/// <summary>The same actions at every width (decision 1091), in a real browser: what a page shows loaded at a width is what it shows after being made that wide without a reload.</summary>
public partial class SoftNavBrowserTests
{
    private const string ManyActions = "/base/catalog/delete-bar?others=4&long=1&job=1";

    // what a person can reach: the keys on show and the lines of a "⋮" whose key is on show, in order, by their words
    private const string Actions = "(() => { const on = (e) => e.getClientRects().length > 0; const all = (s) => [...document.querySelectorAll(s)];" +
        " const acts = '.btn, b-jobkey, .bar-del-form'; let found = all('.shell-head .top-acts > :is(' + acts + '), .actions-dock .dock-acts > :is(' + acts + ')').filter((e) => on(e) && !e.matches('.page-more-btn'));" +
        " if (all('.shell-head > .head-more').some(on)) found = found.concat(all('.head-more-menu > .menu-item, .head-more-menu > b-jobkey, .head-more-menu > form .menu-item, .head-more-menu > .del-line > *'));" +
        " if (all('.actions-dock .page-more-btn').some(on)) found = found.concat(all('.actions-dock .act-menu > .menu-item, .actions-dock .act-menu > b-jobkey, .actions-dock .act-menu > form .menu-item, .actions-dock .act-menu > .del-line > *'));" +
        " return found.filter((e) => !e.matches('.top-ai')).map((e) => (e.querySelector('.act-label, .jk-label, .grow') ?? e).textContent.replace(/\\s+/g, ' ').trim()).join(' | '); })()";

    private static string Set(string actions) => string.Join(" | ", actions.Split(" | ").Order(StringComparer.Ordinal));

    [Fact]
    public async Task Every_width_shows_the_same_actions_and_a_changed_width_equals_a_fresh_load()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        var fresh = new Dictionary<int, string>();
        foreach (var width in new[] { 390, 430, 600, 899, 1440 })
        {
            await page.WidthAsync(width);
            await page.LoadAsync(ManyActions, width);
            fresh[width] = await page.TextAsync(Actions);
        }
        Assert.Equal(6, fresh[390].Split(" | ").Length);      // four actions, the job's key and Delete
        foreach (var width in new[] { 430, 600, 899 }) Assert.Equal(fresh[390], fresh[width]);      // the same words in the same order
        Assert.Equal(Set(fresh[390]), Set(fresh[1440]));
        // loaded wide, made a phone without a reload, and back
        var back = fresh[1440];
        await page.WidthAsync(390);
        await page.UntilAsync($"{Actions} === '{fresh[390]}'");
        await page.WidthAsync(1440);
        await page.UntilAsync($"{Actions} === '{back}'");
        page.AssertNoScriptError();
    }
}
