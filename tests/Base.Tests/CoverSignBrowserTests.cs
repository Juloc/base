namespace Base.Tests;

/// <summary>A cover that cannot be loaded, seen in a real browser: its sign stands there, no broken picture.</summary>
public partial class SoftNavBrowserTests
{
    [Fact]
    public async Task A_cover_that_cannot_be_loaded_shows_its_sign_and_one_that_can_hides_it()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(390, 844);
        await page.LoadAsync("/base/catalog?only=lessons-of-a-day&bare=1", 390);
        await page.UntilAsync("customElements.get('b-picture') && document.querySelector('.cover-sign > img')?.naturalWidth > 0");
        const string top = "(e => { e.scrollIntoView({ block: 'center' }); const r = e.getBoundingClientRect(); return document.elementFromPoint(r.x + r.width / 2, r.y + r.height / 2).closest('img, svg')?.tagName.toLowerCase(); })";
        Assert.Equal("img", await page.TextAsync(top + "(document.querySelector('.cover-sign:has(img)'))"));
        // the same tile, asked for a picture that is not there
        await page.RunAsync("{ const t = document.querySelector('.cover-sign:has(img)').cloneNode(true); t.id = 'gone'; t.querySelector('img').src = '/base/catalog/sample/none.svg'; document.querySelector('.cover-sign:has(img)').after(t); }");
        await page.UntilAsync("document.querySelector('#gone > img').classList.contains('lost')");
        Assert.Equal("svg", await page.TextAsync(top + "(document.querySelector('#gone'))"));
        if (Environment.GetEnvironmentVariable("OVER_PICTURES") is { Length: > 0 } folder) await page.PictureAsync(Path.Combine(folder, "cover-sign.png"));
    }
}
