using System.Globalization;

namespace Base.Tests;

/// <summary>The clock face in the real browser (decision 1093): the hand is dragged to an hour and a minute, "Done" writes the real time field.</summary>
public partial class SoftNavBrowserTests
{
    [Fact]
    public async Task The_hand_is_dragged_to_an_hour_and_a_minute_and_done_writes_the_field()
    {
        const string Value = "document.querySelector('b-clockpick input[name=\"at\"]').value";
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(1440);
        await page.LoadAsync("/base/catalog?only=clock-and-open-calendar", 1440);
        await page.UntilAsync("!!customElements.get('b-clockpick')");
        await page.ClickAsync("#example-clock");
        await page.UntilAsync("!!document.querySelector('.ck-pop .ck-face')");
        var scale = double.Parse(await page.TextAsync("String(document.querySelector('.ck-pop .ck-face').getBoundingClientRect().width / 256)"), CultureInfo.InvariantCulture);
        // 14 is on the inner ring at two o'clock, 37 minutes at 222 degrees
        Task To(double degrees, int radius) => page.DragAsync(".ck-pop .ck-face", (int)Math.Round(radius * scale * Math.Sin(degrees * Math.PI / 180)), (int)Math.Round(-radius * scale * Math.Cos(degrees * Math.PI / 180)));
        await To(60, 68);
        await page.UntilAsync("document.querySelectorAll('.ck-pop .ck-plate')[1].classList.contains('on')");          // after the hour: the minutes
        await To(222, 104);
        Assert.Equal("14:37", await page.TextAsync("[...document.querySelectorAll('.ck-pop .ck-plate')].map((e) => e.value).join(':')"));
        await page.ClickAsync(".ck-pop .ck-foot .btn.go");
        await page.UntilAsync($"{Value} === '14:37' && !document.querySelector('.ck-pop')");
        page.AssertNoScriptError();
    }
}
