using System.Net;
using System.Text.Json;
using Base.Accounts;
using Base.Core;
using Base.Web;
using Base.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using StartApp;

namespace Base.Tests;

/// <summary>A name per language (decision 994): the page's language decides where a person reads the name; the one name stays where it is an identity or no language is known; an app that sets nothing shows what it showed.</summary>
public class LocalNameTests
{
    private static readonly Localized Local = new("Machines", "Rechner");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<StartAppKit> StartAsync(TestDb db, bool local = true) =>
        StartAppKit.StartAsync(db, options: o => local ? o with { LocalName = Local } : o);

    /// <summary>A page as a browser of this language asks for it; a signed-in person's own language wins over it.</summary>
    private static async Task<string> Page(StartAppKit kit, string path, string? language = null, TestPerson? who = null, bool part = false)
    {
        var req = kit.Get(path, who?.Token);
        req.Headers.Add("Accept", "text/html");
        if (language is not null) req.Headers.Add("Accept-Language", language);
        if (part) req.Headers.Add("X-Base-Part", "1");
        var response = await kit.Client.SendAsync(req, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await StartAppKit.Html(response);
    }

    private static async Task<HttpResponseMessage> Plain(StartAppKit kit, string path, string language, string? etag = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, path);
        req.Headers.Add("Accept-Language", language);
        if (etag is not null) req.Headers.TryAddWithoutValidation("If-None-Match", etag);
        return await kit.Client.SendAsync(req, Ct);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync(Ct)).RootElement.Clone();

    [Fact]
    public void A_name_of_a_language_is_the_local_one_else_the_name()
    {
        var options = StartAppHost.Options with { LocalName = new Localized("Machines") };
        Assert.Equal(("Machines", "Start App", "Start App"), (options.NameFor("en"), options.NameFor("de"), options.NameFor("id")));
        Assert.Equal("Start App", StartAppHost.Options.NameFor("de"));
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("  ", "Rechner")]
    [InlineData("Machines", "")]
    [InlineData("Machines", "a name that is much longer than the sixty characters a name of an app may have")]
    [InlineData("a name that is much longer than the sixty characters a name of an app may have", null)]
    public void An_empty_or_too_long_local_name_stops_the_start(string en, string? de) =>
        Assert.Throws<InvalidOperationException>(() => Describe.Check(StartAppHost.Options with { LocalName = new Localized(en, de) }));

    [Fact]
    public async Task The_head_the_menu_and_the_title_show_the_persons_own_name_one_after_the_other()
    {
        await using var db = await TestDb.CreateAsync();
        await using var kit = await StartAsync(db);
        var anna = await kit.AddPersonAsync("anna", "admin", "de");
        var ben = await kit.AddPersonAsync("ben", "admin", "en");
        for (var round = 0; round < 2; round++)
        {
            // the person's own setting wins over the browser's language
            var german = await Page(kit, "/", "en", anna);
            Assert.Contains(" · Rechner</title>", german);
            Assert.Contains("<b>Rechner</b>", german);
            Assert.DoesNotContain("Machines", german);
            var english = await Page(kit, "/", "de", ben);
            Assert.Contains(" · Machines</title>", english);
            Assert.Contains("<b>Machines</b>", english);
            Assert.DoesNotContain("Rechner", english);
        }
        Assert.Contains("in Rechner nutzen", await Page(kit, "/settings/ai-tools", who: anna));
        Assert.Contains("in Machines", await Page(kit, "/settings/ai-tools", who: ben));
    }

    [Fact]
    public async Task The_door_speaks_the_browsers_language()
    {
        await using var db = await TestDb.CreateAsync();
        await using var kit = await StartAsync(db);
        var setup = await Page(kit, "/setup", "de");
        Assert.Contains("Willkommen bei Rechner", setup);
        Assert.DoesNotContain("Machines", setup);
        Assert.Contains("Welcome to Machines", await Page(kit, "/setup", "en"));

        var (_, token, _) = await kit.Accounts.SetUpAsync("jul");
        var made = await kit.Accounts.People.CreateAsync(await kit.Accounts.WhoAsync(token), "anna", "member", TestAccounts.Ip);
        Assert.True(made.Ok, made.Error?.Code);
        var invite = "/invite/" + made.Value.Invite.Token;
        foreach (var path in new[] { "/sign-in", invite })
        {
            var german = await Page(kit, path, "de");
            Assert.Contains(" · Rechner</title>", german);
            Assert.DoesNotContain("Machines", german);
            var english = await Page(kit, path, "en");
            Assert.Contains(" · Machines</title>", english);
            Assert.DoesNotContain("Rechner", english);
        }
        Assert.Contains("Rechner", await Page(kit, invite, "de"));
    }

    [Fact]
    public async Task The_notification_list_names_the_app_in_the_persons_language()
    {
        await using var db = await TestDb.CreateAsync();
        await using var kit = await StartAsync(db);
        var anna = await kit.AddPersonAsync("anna", "admin", "de");
        var ben = await kit.AddPersonAsync("ben", "admin", "en");
        var notifier = kit.App.Services.GetRequiredService<Notifier>();
        await notifier.SendAsync(anna.Id, new NotificationDraft("a", "Eins"), Ct);
        await notifier.SendAsync(ben.Id, new NotificationDraft("a", "One"), Ct);
        foreach (var path in new[] { "/notifications", "/notifications/panel" })
        {
            var german = await Page(kit, path, who: anna, part: path.EndsWith("panel", StringComparison.Ordinal));
            var english = await Page(kit, path, who: ben, part: path.EndsWith("panel", StringComparison.Ordinal));
            Assert.Contains("Rechner", german);
            Assert.DoesNotContain("Machines", german);
            Assert.Contains("Machines", english);
            Assert.DoesNotContain("Rechner", english);
        }
    }

    [Fact]
    public async Task About_tells_both_names_beside_the_one_name()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var about = await Json(await Plain(kit, "/api/about", "de"));
        Assert.Equal("Start App", about.GetProperty("name").GetString());
        Assert.Equal("Machines", about.GetProperty("names").GetProperty("en").GetString());
        Assert.Equal("Rechner", about.GetProperty("names").GetProperty("de").GetString());
        Assert.Equal(1, about.GetProperty("contract").GetInt32());
    }

    [Fact]
    public async Task The_manifest_and_the_platform_document_follow_the_request_language()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var german = await Plain(kit, "/manifest.webmanifest", "de");
        var english = await Plain(kit, "/manifest.webmanifest", "en");
        Assert.Equal(("Rechner", "de"), ((await Json(german)).GetProperty("name").GetString(), (await Json(german)).GetProperty("lang").GetString()));
        Assert.Equal("Machines", (await Json(english)).GetProperty("short_name").GetString());
        Assert.Contains("Accept-Language", german.Headers.Vary);
        Assert.NotEqual(german.Headers.ETag!.Tag, english.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.NotModified, (await Plain(kit, "/manifest.webmanifest", "de", german.Headers.ETag.Tag)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Plain(kit, "/manifest.webmanifest", "en", german.Headers.ETag.Tag)).StatusCode);

        Assert.Equal("Rechner", (await Json(await Plain(kit, "/api", "de"))).GetProperty("app").GetProperty("name").GetString());
        Assert.Equal("Machines", (await Json(await Plain(kit, "/api", "en"))).GetProperty("app").GetProperty("name").GetString());
    }

    [Fact]
    public async Task An_app_without_local_names_answers_as_before()
    {
        await using var db = await TestDb.CreateAsync();
        await using var kit = await StartAsync(db, local: false);
        var anna = await kit.AddPersonAsync("anna", "admin", "de");
        var home = await Page(kit, "/", who: anna);
        Assert.Contains(" · Start App</title>", home);
        Assert.Contains("<b>Start App</b>", home);
        Assert.False((await Json(await Plain(kit, "/api/about", "de"))).TryGetProperty("names", out _));
        var manifest = await Plain(kit, "/manifest.webmanifest", "en");
        Assert.DoesNotContain("Accept-Language", manifest.Headers.Vary);
        Assert.Equal("Start App", (await Json(manifest)).GetProperty("name").GetString());
        Assert.Equal((await Plain(kit, "/manifest.webmanifest", "de")).Headers.ETag!.Tag, manifest.Headers.ETag!.Tag);
    }
}
