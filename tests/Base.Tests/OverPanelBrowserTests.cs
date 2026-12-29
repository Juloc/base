namespace Base.Tests;

/// <summary>The keys of an <c>OverPanel</c> as a person sees them, in a real browser: the signs that take room are counted, not the rules of the stylesheet (in dev.171 the right rule stood in the file and lost).</summary>
public partial class SoftNavBrowserTests
{
    private const string SeenSigns = "[...document.querySelectorAll('{0} .icon')].filter(e => e.getClientRects().length > 0).map(e => e.classList[1]).join()";

    [Fact]
    public async Task The_close_key_of_a_panel_shows_the_cross_and_over_another_panel_the_arrow()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        foreach (var (width, height) in new[] { (390, 844), (1440, 900) })
        {
            await page.WidthAsync(width, height);
            await page.LoadAsync("/base/catalog?only=panel-over-a-picture&bare=1", width);
            // two real panels made of the example, the second opened from inside the first, as a player's settings open its subtitles
            await page.RunAsync("""
                { const held = document.querySelector('#over-look');
                  for (const id of ['first', 'second']) { const p = held.cloneNode(true); p.id = id; p.classList.remove('held'); p.setAttribute('popover', 'auto'); held.after(p); if (id === 'second') document.querySelector('#first').after(p); }
                  const key = document.createElement('button'); key.setAttribute('popovertarget', 'second'); key.id = 'opens'; document.querySelector('#first .over-body').prepend(key);
                  document.querySelector('#first').showPopover(); }
                """);
            Assert.Equal("over-x", await page.TextAsync(SeenSigns.Replace("{0}", "#first > .over-head")));
            if (Environment.GetEnvironmentVariable("OVER_PICTURES") is { Length: > 0 } folder) await page.PictureAsync(Path.Combine(folder, $"over-{width}-one.png"));
            await page.ClickAsync("#opens");
            await page.UntilAsync("document.querySelector('#first').matches(':popover-open') && document.querySelector('#second').matches(':popover-open')");
            Assert.Equal("over-back", await page.TextAsync(SeenSigns.Replace("{0}", "#second > .over-head")));
            if (Environment.GetEnvironmentVariable("OVER_PICTURES") is { Length: > 0 } two) await page.PictureAsync(Path.Combine(two, $"over-{width}-two.png"));
        }
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task A_key_with_two_signs_shows_one_and_the_other_while_it_is_on()
    {
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(1440, 900);
        await page.LoadAsync("/base/catalog?only=keys-over-a-picture&bare=1", 1440);
        const string seen = "[...document.querySelectorAll('.over-key.two .icon')].map(e => e.getClientRects().length > 0 ? 1 : 0).join()";
        Assert.Equal("1,0", await page.TextAsync(seen));
        await page.RunAsync("document.querySelector('.over-key.two').dataset.on = ''");
        Assert.Equal("0,1", await page.TextAsync(seen));
    }
}
