using Base.Core;
using Base.Service;
using Base.Ui;

namespace Base.Tests;

/// <summary>A <see cref="Deferred"/> writes the part of an address into the page with the page (decision 878): the same person, the part's own permission, its query and route, no script, no skeleton, and a part that fails leaves one line.</summary>
public class DeferredInlineTests
{
    [Page("/probe-parts", "items.read")]
    public sealed class ProbePage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

        public override void Define(PageBody page)
        {
            page.WithoutHead();
            page.Add(new Deferred("/probe-part/open/7?word=hi", 40));
            page.Add(new Deferred("/probe-part/secret", 40));
            page.Add(new Deferred("/probe-part/broken", 40));
            page.Add(new Deferred("/probe-part/slow", 40));
            page.Add(new Deferred("/probe-part/nothing-here", 40));
            page.Add(new Deferred("/probe-part/open/abc", 40));       // the route wants a number
        }
    }

    [Part("/probe-part/open/{n:int}", "items.read")]
    public sealed class OpenPart : Part
    {
        private string _said = "";

        public override ValueTask Load(PageContext c)
        {
            _said = "open:" + c.Route("n") + ":" + c.Query("word") + ":" + (c.Caller is null ? "nobody" : "somebody");
            return ValueTask.CompletedTask;
        }

        public override IComponent Define() => new El(Tag.P, new Text(_said));
    }

    [Part("/probe-part/secret", "items.write")]
    public sealed class SecretPart : Part
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

        public override IComponent Define() => new El(Tag.P, new Text("only-for-writers"));
    }

    [Part("/probe-part/broken", "items.read")]
    public sealed class BrokenPart : Part
    {
        public override ValueTask Load(PageContext c) => throw new InvalidOperationException("probe: broken on purpose");

        public override IComponent Define() => new El(Tag.P, new Text("never"));
    }

    [Part("/probe-part/slow", "items.read")]
    [Budget(Ms = 20)]
    public sealed class SlowPart : Part
    {
        public override async ValueTask Load(PageContext c) => await Task.Delay(TimeSpan.FromSeconds(30), c.Ct);

        public override IComponent Define() => new El(Tag.P, new Text("never-either"));
    }

    private static Task<StartAppKit> StartAsync(TestDb db) => StartAppKit.StartAsync(db, map: app => app.MapPages(
        t => t == typeof(ProbePage) || t == typeof(OpenPart) || t == typeof(SecretPart) || t == typeof(BrokenPart) || t == typeof(SlowPart), typeof(DeferredInlineTests).Assembly));

    [Fact]
    public async Task The_part_is_written_with_the_page_with_its_route_query_and_person_and_a_part_that_fails_leaves_one_line()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var member = await kit.AddPersonAsync("Test Person", "member", "en");
        var html = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/probe-parts", member.Token)));

        Assert.Contains("<p>open:7:hi:somebody</p>", html);
        Assert.Contains("only-for-writers", html);
        Assert.DoesNotContain("never", html);
        Assert.Equal(4, html.Split("This part could not be loaded.").Length - 1);      // broken, too slow, no part, a route that does not match
        Assert.DoesNotContain("<!--part:", html);
        Assert.DoesNotContain("b-deferred", html);
        Assert.DoesNotContain("c/Deferred", html);
    }

    [Fact]
    public async Task A_part_the_person_may_not_see_is_not_written()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var viewer = await kit.AddPersonAsync("Test Viewer", "viewer", "en");
        var html = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/probe-parts", viewer.Token)));

        Assert.Contains("open:7:hi:somebody", html);
        Assert.DoesNotContain("only-for-writers", html);
        Assert.DoesNotContain("<!--part:", html);
    }
}
