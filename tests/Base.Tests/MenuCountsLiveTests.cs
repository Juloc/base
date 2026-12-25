using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Base.Service;
using Base.Ui;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>The numbers of the menu on the open pages (decision 1040): the event carries nothing and reaches the people named, the part answers for the caller alone and only with places the caller may open, a page's own badge is named so the script leaves it.</summary>
public class MenuCountsLiveTests
{
    private sealed class Memory : IMenuBadges
    {
        public readonly List<string> Asked = [];
        public int Count = 7;
        public MenuBadge For(Place place, Caller caller)
        {
            lock (Asked) Asked.Add(place.Path);
            return place.Path == "/timeline" ? MenuBadge.Of(Count) : MenuBadge.None;
        }
    }

    private static HttpRequestMessage Part(StartAppKit kit, TestPerson? who)
    {
        var request = kit.Get(NotifyHost.MenuAt, who?.Token);
        request.Headers.Add("X-Base-Part", "1");
        return request;
    }

    [Fact]
    public async Task The_part_answers_the_callers_own_places_only_and_is_refused_without_a_session()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var memory = new Memory();
        await using var kit = await StartAppKit.StartAsync(db, configure: b => b.Services.AddSingleton<IMenuBadges>(memory));
        var member = await kit.AddPersonAsync("mia", "member");
        var guest = await kit.AddPersonAsync("gus", "guest");
        var ct = TestContext.Current.CancellationToken;

        Assert.Equal(HttpStatusCode.Unauthorized, (await kit.Client.SendAsync(Part(kit, null), ct)).StatusCode);

        var html = await StartAppKit.Html(await kit.Client.SendAsync(Part(kit, member), ct));
        Assert.Contains("data-place=\"/timeline\"", html);
        Assert.Contains("<span aria-hidden=\"true\">7</span>", html);
        Assert.DoesNotContain("<nav", html);                                    // the part alone, no shell
        memory.Count = 0;                                                       // fallen to nothing: the place stays named, without a badge
        html = await StartAppKit.Html(await kit.Client.SendAsync(Part(kit, member), ct));
        Assert.Contains("data-place=\"/timeline\"", html);
        Assert.DoesNotContain("nav-badge", html);

        memory.Count = 7;
        lock (memory.Asked) memory.Asked.Clear();
        var guestHtml = await StartAppKit.Html(await kit.Client.SendAsync(Part(kit, guest), ct));
        Assert.DoesNotContain("data-place=\"/timeline\"", guestHtml);
        Assert.DoesNotContain("nav-badge", guestHtml);
        lock (memory.Asked) Assert.DoesNotContain("/timeline", memory.Asked);

        // the sums of the phone (decision 1028) name only places the caller may open
        Assert.Contains("data-alarm=\"admin\" data-of=\"\"", guestHtml);
        Assert.Contains("data-alarm=\"both\"", guestHtml);

        // the places the part names are those the frame links for that person, never one more
        var page = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/settings", guest.Token), ct));
        foreach (Match m in Regex.Matches(guestHtml, "data-place=\"([^\"]+)\"")) Assert.Contains("href=\"" + m.Groups[1].Value + "\"", page);
    }

    [Fact]
    public async Task A_page_names_the_badge_it_gave_itself_so_the_live_counts_leave_it()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var member = await kit.AddPersonAsync("mia", "member");
        var page = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/settings", member.Token), TestContext.Current.CancellationToken));
        Assert.Contains("data-menu=\"" + NotifyHost.MenuAt + "\"", page);
        Assert.DoesNotContain("data-own-badges", page);                         // this page gives no badge of its own


        var admin = await kit.AddPersonAsync("ada", "admin");                   // the catalogue gives two badges of its own
        var gives = await StartAppKit.Html(await kit.Client.SendAsync(kit.Get("/base/catalog", admin.Token), TestContext.Current.CancellationToken));
        Assert.Contains("data-own-badges=\"/ /timeline\"", gives);
    }

    private static async Task<(HttpResponseMessage Response, StreamReader Lines)> OpenAsync(StartAppKit kit, TestPerson who)
    {
        var response = await kit.Client.SendAsync(kit.Get(NotifyHost.Stream, who.Token), HttpCompletionOption.ResponseHeadersRead, TestContext.Current.CancellationToken);
        var lines = new StreamReader(await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken));
        Assert.Equal(": ready", await ReadBlockAsync(lines));
        return (response, lines);
    }

    private static async Task<string> ReadBlockAsync(StreamReader r)
    {
        var sb = new StringBuilder();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (await r.ReadLineAsync(timeout.Token) is { Length: > 0 } line) sb.Append(line).Append('\n');
        return sb.ToString().Trim();
    }

    [Fact]
    public async Task The_event_carries_nothing_comes_once_for_a_burst_and_reaches_the_named_person_only()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var member = await kit.AddPersonAsync("Test Person", "member");
        var other = await kit.AddPersonAsync("Test Other", "member");
        var counts = kit.App.Services.GetRequiredService<MenuCountsLive>();
        var hub = kit.App.Services.GetRequiredService<LiveHub>();
        var (mine, myLines) = await OpenAsync(kit, member);
        var (theirs, theirLines) = await OpenAsync(kit, other);
        using (mine)
        using (theirs)
        {
            for (var i = 0; i < 100; i++) counts.Changed(member.Id);
            Assert.Equal("event: menu\ndata:", await ReadBlockAsync(myLines));
            // a mark behind the burst: the next thing each stream reads is the mark, so no second menu event and none for the other person
            hub.Publish(Base.Web.Notifications.Notifier.Topic(member.Id), "mark");
            hub.Publish(Base.Web.Notifications.Notifier.Topic(other.Id), "mark");
            Assert.Equal("event: mark\ndata:", await ReadBlockAsync(myLines));
            Assert.Equal("event: mark\ndata:", await ReadBlockAsync(theirLines));

            counts.Changed();
            Assert.Equal("event: menu\ndata:", await ReadBlockAsync(myLines));
            Assert.Equal("event: menu\ndata:", await ReadBlockAsync(theirLines));
        }
    }

    [Fact]
    public async Task What_the_script_gathers_is_checked_in_node() => await NodeRun.Test("menu-counts.test.mjs", TestContext.Current.CancellationToken, "Notify/MenuCountsPlan.js");

    [Fact]
    public void The_script_asks_after_the_event_and_leaves_a_pages_own_badge()
    {
        var notify = Repo.Read("src", "Base.Ui", "Components", "Notify", "Notify.js");
        Assert.Contains("'menu'", notify);
        Assert.Contains("ownBadges", notify);
        Assert.Contains("visibilitychange", notify);
    }
}
