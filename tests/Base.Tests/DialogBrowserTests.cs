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
}
