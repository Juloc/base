namespace Base.Tests;

/// <summary>The keys at the ends of a row (RowEnds, decision 1110) measured in a real browser: the stylesheet alone says which is there, so the classes of the script change nothing, and a row that fits has none.</summary>
public partial class SoftNavBrowserTests
{
    // for every row with keys: what there is to see and what the row's scroll place asks for
    private const string RowKeys = """
        JSON.stringify([...document.querySelectorAll('.swipe:has(~ .swipe-end)')].map((row) => {
          const max = row.scrollWidth - row.clientWidth - parseFloat(getComputedStyle(row).paddingRight), at = row.scrollLeft;
          const seen = (step) => getComputedStyle(row.parentElement.querySelector(`:scope > .swipe-end[data-step="${step}"]`)).visibility === 'visible';
          return { row: row.className, at: Math.round(at), back: seen(-1), on: seen(1), more: row.scrollWidth > row.clientWidth && at > 2, further: max > 2 && at < max - 2 };
        }))
        """;

    [Fact]
    public async Task The_keys_of_a_row_follow_its_scroll_place_without_the_scripts_classes()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        var seen = new List<string>();
        foreach (var width in new[] { 390, 1440 })
        {
            await page.WidthAsync(width, 900);
            await page.LoadAsync("/base/catalog?group=media", width);
            // the catalogue's rows fit: a narrow place makes them longer than it (and one stays as it is)
            await page.RunAsync("[...document.querySelectorAll('.swipe:has(~ .swipe-end)')].slice(1).forEach((row) => { row.parentElement.style.width = '140px'; row.style.width = '140px'; row.style.minWidth = '0'; row.style.alignSelf = 'flex-start'; })");
            await Task.Delay(300, TestContext.Current.CancellationToken);
            foreach (var place in new[] { "0", "60", "100000" })
            {
                await page.RunAsync($"document.querySelectorAll('.swipe:has(~ .swipe-end)').forEach((row) => {{ row.scrollLeft = {place}; row.classList.remove('more-left', 'more-right'); }})");
                await Task.Delay(300, TestContext.Current.CancellationToken);
                foreach (var row in System.Text.Json.Nodes.JsonNode.Parse(await page.TextAsync(RowKeys))!.AsArray())
                {
                    seen.Add($"back={row!["back"]} on={row["on"]}");
                    Assert.True((bool)row!["back"]! == (bool)row["more"]! && (bool)row["on"]! == (bool)row["further"]!, $"{width} px, scrolled to {place}: {row.ToJsonString()}");
                }
            }
        }
        // a box that reaches to the window's edge: the keys and their press areas stay inside it
        await page.WidthAsync(390, 900);
        await page.LoadAsync("/base/catalog?group=media", 390);
        await page.RunAsync("document.querySelectorAll('.swipe:has(~ .swipe-end)').forEach((row) => { const box = row.parentElement; box.style.position = 'fixed'; box.style.left = '0'; box.style.margin = '0'; box.style.width = '390px'; box.style.top = '100px'; })");
        Assert.Equal("[]", await page.TextAsync("JSON.stringify([...document.querySelectorAll('.swipe-end')].map((key) => { const r = key.getBoundingClientRect(), s = getComputedStyle(key, '::before'); return { in: key.parentElement.className, step: key.dataset.step, from: r.left + parseFloat(s.left), to: r.right - parseFloat(s.right), shown: getComputedStyle(key).display }; }).filter((k) => k.shown !== 'none' && (k.to > 390.5 || k.from < -0.5)))"));
        Assert.Contains(seen, x => x.Contains("back=true", StringComparison.Ordinal));        // the test has seen both keys
        Assert.Contains(seen, x => x.Contains("on=true", StringComparison.Ordinal));
    }
}
