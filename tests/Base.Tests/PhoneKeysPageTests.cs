using Base.Service;
using Base.Ui;

namespace Base.Tests;

/// <summary>The icon keys of a phone's bar as a page is written (decision 1101): the filters and the actions say their place, their lines in the "⋮" the same, and there is no "⋮" class <c>end</c> while something else is in it.</summary>
public class PhoneKeysPageTests
{
    [Page("/probe-keys", Permissions.Session)]
    public sealed class KeysPage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page)
        {
            page.Title("settings.title");
            page.Add(new Toolbar("common.search", "/probe-keys") { Filters = [new ToolbarFilter("#f", "common.search", Ic.Sliders, 2)] });
            page.Add(new ActionBar(null, null, new LinkButton("/probe-new", "common.save", true) { IconName = Ic.Check }, new LinkButton("/probe-a", "common.back", ButtonKind.Tonal) { IconName = Ic.Edit }));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Keys_and_lines_carry_the_same_place(bool ai)
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, options: o => ai ? o : o with { AiPage = null }, map: app => app.MapPages(t => t == typeof(KeysPage), typeof(PhoneKeysPageTests).Assembly));
        var person = await kit.AddPersonAsync("Test Person", "member", "en");

        var html = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/probe-keys", person.Token), TestContext.Current.CancellationToken));
        var head = html[html.IndexOf("<header class=\"shell-head", StringComparison.Ordinal)..html.IndexOf("</header>", StringComparison.Ordinal)];
        // the fixed places are search, the main action and the person (3): the filter is place 4, the action place 5. With nothing else in the "⋮" the last one is marked and the "⋮" goes where it fits; an app with the AI has its line there
        var end = ai ? "" : " end";

        Assert.StartsWith("<header class=\"shell-head kt-", head);
        Assert.Matches("class=\"[^\"]*top-key at-4\"[^>]*aria-label=\"[^\"]*\\(2\\)\"", head);
        Assert.Matches($"class=\"[^\"]*top-key at-5{end}\"", head);
        Assert.Matches("class=\"menu-item top-line at-4\"", head);
        Assert.Matches($"class=\"menu-item top-line at-5{end}\"", head);
        Assert.Matches("class=\"head-dot on-filter at-4\"", head);
        Assert.Equal(!ai, head.Contains("head-more at-5 end", StringComparison.Ordinal));
    }
}
