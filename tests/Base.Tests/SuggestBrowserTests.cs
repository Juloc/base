namespace Base.Tests;

/// <summary>Suggestions in a real browser (decision 1181): typing shows links, arrow down walks into them, Escape closes, and the empty field shows the searches done before.</summary>
public partial class SoftNavBrowserTests
{
    [Fact]
    public async Task Typing_shows_suggestions_the_keys_walk_them_and_the_empty_field_keeps_the_last_searches()
    {
        await using var page = await Page.OpenAsync(role: "admin", mouse: true);
        await page.WidthAsync(1280, 800);
        await page.LoadAsync("/base/catalog?only=search-with-suggestions", 1280);
        const string Field = "document.querySelector('.fb-search input')";
        const string Box = "document.querySelector('.fb-suggest .search-results')";
        const string Press = "document.activeElement.dispatchEvent(new KeyboardEvent('keydown', {{ key: '{0}', bubbles: true, cancelable: true }}))";
        await page.UntilAsync("customElements.get('b-search') !== undefined");
        await page.RunAsync($"{Field}.focus(); {Field}.value = 'len'; {Field}.dispatchEvent(new Event('input', {{ bubbles: true }}))");
        await page.UntilAsync($"!!{Box}.querySelector('a.row mark')");
        await page.RunAsync(string.Format(Press, "ArrowDown"));
        Assert.True(await page.IsAsync("document.activeElement.matches('.fb-suggest a.row')"));
        await page.RunAsync(string.Format(Press, "Escape"));
        Assert.True(await page.IsAsync($"{Box}.hidden && document.activeElement === {Field}"));
        // a search done: kept, and shown in the empty field with a key that removes it
        await page.RunAsync($"{Field}.value = 'bill'; {Field}.form.requestSubmit()");
        await page.UntilAsync("location.search.includes('q=bill') && document.readyState === 'complete' && customElements.get('b-search') !== undefined");
        await page.LoadAsync("/base/catalog?only=search-with-suggestions", 1280);
        await page.UntilAsync("customElements.get('b-search') !== undefined");
        await page.RunAsync($"{Field}.focus(); {Field}.click()");          // headless: a page without the window's focus tells no focus event
        await page.UntilAsync($"{Box}.querySelector('a.row .rn')?.textContent === 'bill'");
        await page.UntilAsync($"{Box}.querySelector('a.row .rn')?.textContent === 'bill'");
        await page.RunAsync($"{Box}.querySelector('.fb-forget').click()");
        Assert.True(await page.IsAsync($"{Box}.hidden"));
        page.AssertNoScriptError();
    }
}
