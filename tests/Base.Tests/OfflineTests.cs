using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Base.Core;
using Base.Service;
using Base.Ui;
using Base.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StartApp;

namespace Base.Tests;

/// <summary>
/// The offline sets (decision 908, SEC-08): the two addresses of a set (each action once, only the person's own, the rights of now, the form token), what tells a device to delete, the ready rule for ticks, the time of a device,
/// what stops the start, the shell and the rule of the worker. The device side runs in a real browser: <c>tools/offline-flow.sh</c> (docs/FLOWS.md).
/// </summary>
public class OfflineTests
{
    private const string Set = "quick";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<StartAppKit> StartAsync(TestDb db, Func<BaseAppOptions, BaseAppOptions>? more = null, Action<WebApplicationBuilder>? configure = null) =>
        StartAppKit.StartAsync(db, options: o => (more ?? (x => x))(o with { Offline = [StartAppHost.QuickList] }), configure: configure);

    // ---- the calls of a device ----

    private static HttpRequestMessage Read(StartAppKit kit, TestPerson? who, Guid device, string set = Set, bool header = true)
    {
        var req = kit.Get("/api/offline/" + set, who?.Token);
        if (header) req.Headers.Add("X-Base", "1");
        req.Headers.Add("X-Base-Device", device.ToString("D"));
        return req;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Json(StartAppKit kit, HttpRequestMessage req)
    {
        var response = await kit.Client.SendAsync(req, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        return (response.StatusCode, text.Length > 0 && text[0] == '{' ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    private static HttpRequestMessage Send(StartAppKit kit, TestPerson who, Guid device, object[] actions, string? token = null, Guid? person = null, string? origin = null, bool header = true, string set = Set)
    {
        var body = JsonSerializer.Serialize(new { token = token ?? who.FormToken, person = person ?? who.Id, actions });
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/offline/" + set) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        req.Headers.Add("Cookie", StartAppKit.Cookie + "=" + who.Token);
        req.Headers.Add("Origin", origin ?? kit.Origin);
        if (header) req.Headers.Add("X-Base", "1");
        req.Headers.Add("X-Base-Device", device.ToString("D"));
        return req;
    }

    private static object Add(Guid id, string text, DateTimeOffset? at = null) => new { id, name = "add", at = (at ?? DateTimeOffset.UtcNow).ToString("O"), input = new { text } };

    private static object Tick(Guid row, string version, bool done, Guid? id = null) =>
        new { id = id ?? Ids.New(), name = "tick", at = DateTimeOffset.UtcNow.ToString("O"), row = row.ToString("D"), version, input = new { done } };

    private static string[] States(JsonElement body) => [.. body.GetProperty("answers").EnumerateArray().Select(a => a.GetProperty("state").GetString()!)];

    private static async Task<Guid> ItemAsync(TestDb db, Guid user, string title)
    {
        var id = Ids.New();
        await db.ExecAsync("insert into sk_items (id, user_id, title) values ($1, $2, $3)", id, user, title);
        return id;
    }

    private static Task<string> VersionAsync(TestDb db, Guid item) => db.ScalarAsync<string>("select xmin::text from sk_items where id = $1", item);

    private static Task<bool> DoneAsync(TestDb db, Guid item) => db.ScalarAsync<bool>("select done from sk_items where id = $1", item);

    private static Task<long> ItemsAsync(TestDb db) => db.ScalarAsync<long>("select count(*) from sk_items");

    // ---- reading ----

    [Fact]
    public async Task The_read_gives_the_rows_the_person_and_the_token_and_only_to_a_session()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var who = await kit.AddPersonAsync("Ann", "member", "en");
        var item = await ItemAsync(db, who.Id, "Milk <b>");

        var response = await kit.Client.SendAsync(Read(kit, who, Guid.NewGuid()), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
        Assert.Equal(who.Id.ToString("D"), body.GetProperty("person").GetString());
        Assert.Equal(who.FormToken, body.GetProperty("token").GetString());
        Assert.Equal(7, body.GetProperty("days").GetInt32());
        Assert.Equal("en", body.GetProperty("lang").GetString());
        var row = body.GetProperty("rows").EnumerateArray().Single();
        Assert.Equal(item.ToString("D"), row.GetProperty("id").GetString());
        Assert.Equal("Milk <b>", row.GetProperty("text").GetString());
        Assert.Equal(await VersionAsync(db, item), row.GetProperty("version").GetString());

        Assert.Equal(HttpStatusCode.Forbidden, (await Json(kit, Read(kit, who, Guid.NewGuid(), header: false))).Status);       // not a page of this app asking
        Assert.Equal(HttpStatusCode.Unauthorized, (await Json(kit, Read(kit, null, Guid.NewGuid()))).Status);
    }

    // ---- once ----

    [Fact]
    public async Task An_action_sent_twice_runs_once_and_gets_its_first_answer_again()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var who = await kit.AddPersonAsync("Ann", "member", "en");
        var device = Guid.NewGuid();
        var id = Ids.New();

        var first = await Json(kit, Send(kit, who, device, [Add(id, "Milk")]));
        var again = await Json(kit, Send(kit, who, device, [Add(id, "Milk")]));
        Assert.Equal(["done"], States(first.Body));
        Assert.Equal(["done"], States(again.Body));
        Assert.Equal(1, await ItemsAsync(db));

        // two tabs that send the same queue at the same moment: each number still runs once
        var batch = Enumerable.Range(0, 20).Select(i => Add(Ids.New(), "Line " + i)).ToArray();
        var both = await Task.WhenAll(Json(kit, Send(kit, who, device, batch)), Json(kit, Send(kit, who, device, batch)));
        Assert.All(both, r => Assert.Equal(HttpStatusCode.OK, r.Status));
        Assert.All(both, r => Assert.All(States(r.Body), s => Assert.Equal("done", s)));
        Assert.Equal(21, await ItemsAsync(db));
    }

    [Fact]
    public async Task A_dropped_action_is_answered_the_same_way_again_and_old_numbers_are_removed_after_30_days()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var who = await kit.AddPersonAsync("Ann", "member", "en");
        var device = Guid.NewGuid();
        var gone = Tick(Ids.New(), "1", true);
        Assert.Equal(HttpStatusCode.OK, (await Json(kit, Read(kit, who, device))).Status);          // a device reads before it sends

        var first = await Json(kit, Send(kit, who, device, [gone]));
        Assert.Equal(["dropped"], States(first.Body));
        Assert.Equal("no longer there", first.Body.GetProperty("answers")[0].GetProperty("why").GetString());
        var again = await Json(kit, Send(kit, who, device, [gone]));
        Assert.Equal("no longer there", again.Body.GetProperty("answers")[0].GetProperty("why").GetString());

        var store = kit.App.Services.GetRequiredService<OfflineStore>();
        Assert.Equal(0, await store.PurgeAsync(Ct));
        kit.Accounts.Clock.Advance(TimeSpan.FromDays(31));
        Assert.Equal(1, await store.PurgeAsync(Ct));
        kit.Accounts.Clock.Advance(TimeSpan.FromDays(30));
        Assert.Equal(1, await store.PurgeAsync(Ct));          // the device, after 60
    }

    // ---- whose it is, and with which rights ----

    [Fact]
    public async Task B_cannot_send_what_A_queued_and_cannot_touch_a_row_of_A()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var a = await kit.AddPersonAsync("Ann", "member", "en");
        var b = await kit.AddPersonAsync("Bob", "member", "en");
        var item = await ItemAsync(db, a.Id, "Of Ann");
        var version = await VersionAsync(db, item);

        var other = await Json(kit, Send(kit, b, Guid.NewGuid(), [Add(Ids.New(), "Ann wrote this")], person: a.Id));
        Assert.Equal(HttpStatusCode.Conflict, other.Status);
        Assert.Equal("offline.other_person", other.Body.GetProperty("error").GetString());

        var reach = await Json(kit, Send(kit, b, Guid.NewGuid(), [Tick(item, version, true)]));
        Assert.Equal(["dropped"], States(reach.Body));
        Assert.False(await DoneAsync(db, item));
        Assert.Equal(1, await ItemsAsync(db));
    }

    [Fact]
    public async Task Sending_without_the_form_token_of_the_session_is_refused()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var who = await kit.AddPersonAsync("Ann", "member", "en");
        var second = await kit.AddDeviceAsync(who.Id);
        object[] one = [Add(Ids.New(), "Milk")];

        foreach (var request in new[]
        {
            Send(kit, who, Guid.NewGuid(), one, token: ""),
            Send(kit, who, Guid.NewGuid(), one, token: "wrong"),
            Send(kit, who, Guid.NewGuid(), one, token: second.FormToken),          // another session's
            Send(kit, who, Guid.NewGuid(), one, header: false),
            Send(kit, who, Guid.NewGuid(), one, origin: "http://other.example"),
        })
        {
            var refused = await Json(kit, request);
            Assert.Equal(HttpStatusCode.Forbidden, refused.Status);
            Assert.Equal("request.refused", refused.Body.GetProperty("error").GetString());
        }
        Assert.Equal(0, await ItemsAsync(db));
    }

    [Fact]
    public async Task Rights_taken_away_hold_when_an_action_is_sent_later()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db, o => o with { Roles = [.. o.Roles, new("guest", new Localized("Guest", "Gast"), [])] });
        var who = await kit.AddPersonAsync("Ann", "member", "en");
        var device = Guid.NewGuid();
        var item = await ItemAsync(db, who.Id, "Milk");
        var version = await VersionAsync(db, item);

        await db.ExecAsync("update users set roles = '{viewer}' where id = $1", who.Id);          // may still read, no longer write
        var sent = await Json(kit, Send(kit, who, device, [Tick(item, version, true), Add(Ids.New(), "Bread")]));
        Assert.Equal(["dropped", "dropped"], States(sent.Body));
        Assert.Equal("not allowed", sent.Body.GetProperty("answers")[0].GetProperty("why").GetString());
        Assert.False(await DoneAsync(db, item));
        Assert.Equal(1, await ItemsAsync(db));

        await db.ExecAsync("update users set roles = '{guest}' where id = $1", who.Id);           // may not even read: the device deletes its copy
        foreach (var request in new[] { Read(kit, who, device), Send(kit, who, device, [Add(Ids.New(), "Bread")]) })
        {
            var gone = await Json(kit, request);
            Assert.Equal(HttpStatusCode.Gone, gone.Status);
            Assert.Equal("set", gone.Body.GetProperty("scope").GetString());
        }
    }

    [Fact]
    public async Task A_blocked_or_deleted_person_is_told_gone_and_a_session_that_ran_out_is_not()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var ann = await kit.AddPersonAsync("Ann", "member", "en");
        var bob = await kit.AddPersonAsync("Bob", "member", "en");
        var (annDevice, bobDevice) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.OK, (await Json(kit, Read(kit, ann, annDevice))).Status);
        Assert.Equal(HttpStatusCode.OK, (await Json(kit, Read(kit, bob, bobDevice))).Status);

        await db.ExecAsync("delete from sessions");          // ran out, or signed out on another device
        Assert.Equal(HttpStatusCode.Unauthorized, (await Json(kit, Read(kit, ann, annDevice))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Json(kit, Read(kit, ann, Guid.NewGuid()))).Status);

        await db.ExecAsync("update users set state = 'blocked' where id = $1", ann.Id);
        var blocked = await Json(kit, Read(kit, ann, annDevice));
        Assert.Equal(HttpStatusCode.Gone, blocked.Status);
        Assert.Equal("all", blocked.Body.GetProperty("scope").GetString());
        Assert.Equal(HttpStatusCode.Gone, (await Json(kit, Send(kit, ann, annDevice, [Add(Ids.New(), "Late")]))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Json(kit, Read(kit, ann, Guid.NewGuid()))).Status);          // only the device that was hers learns it

        await db.ExecAsync("delete from users where id = $1", bob.Id);
        Assert.Equal(HttpStatusCode.Gone, (await Json(kit, Read(kit, bob, bobDevice))).Status);
        Assert.Equal(0, await ItemsAsync(db));
    }

    // ---- two devices ----

    [Fact]
    public async Task A_late_un_tick_on_an_old_version_leaves_the_newer_tick()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var who = await kit.AddPersonAsync("Ann", "member", "en");
        var (phone, tablet) = (Guid.NewGuid(), Guid.NewGuid());
        var item = await ItemAsync(db, who.Id, "Milk");
        var seen = await VersionAsync(db, item);          // both devices saw this

        Assert.Equal(["done"], States((await Json(kit, Send(kit, who, tablet, [Tick(item, seen, true)]))).Body));
        var late = await Json(kit, Send(kit, who, phone, [Tick(item, seen, false)]));
        Assert.Equal(["dropped"], States(late.Body));
        Assert.Equal("changed meanwhile", late.Body.GetProperty("answers")[0].GetProperty("why").GetString());
        Assert.True(await DoneAsync(db, item));

        // a tick on a row that changed meanwhile still ticks ("in the cart" stays), and says "already" when it is ticked
        Assert.Equal(["already"], States((await Json(kit, Send(kit, who, phone, [Tick(item, seen, true)]))).Body));
        await db.ExecAsync("update sk_items set done = false, note = 'other' where id = $1", item);
        Assert.Equal(["done"], States((await Json(kit, Send(kit, who, phone, [Tick(item, seen, true)]))).Body));
    }

    [Fact]
    public async Task A_device_may_take_back_its_own_tick_although_it_changed_the_version_itself()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var who = await kit.AddPersonAsync("Ann", "member", "en");
        var device = Guid.NewGuid();
        var item = await ItemAsync(db, who.Id, "Milk");
        var seen = await VersionAsync(db, item);

        // both made without a network on the version that was seen, in one batch and in two
        var sent = await Json(kit, Send(kit, who, device, [Tick(item, seen, true), Tick(item, seen, false), Tick(item, seen, true)]));
        Assert.Equal(["done", "done", "done"], States(sent.Body));
        Assert.Equal(["done"], States((await Json(kit, Send(kit, who, device, [Tick(item, seen, false)]))).Body));
        Assert.False(await DoneAsync(db, item));

        // but not after somebody else changed it in between
        Assert.Equal(["done"], States((await Json(kit, Send(kit, who, device, [Tick(item, seen, true)]))).Body));
        await db.ExecAsync("update sk_items set note = 'changed by somebody' where id = $1", item);
        Assert.Equal(["dropped"], States((await Json(kit, Send(kit, who, device, [Tick(item, seen, false)]))).Body));
        Assert.True(await DoneAsync(db, item));
    }

    [Fact]
    public async Task A_line_added_without_a_network_can_be_ticked_and_un_ticked_before_it_was_sent()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var who = await kit.AddPersonAsync("Ann", "member", "en");
        var id = Ids.New();

        var sent = await Json(kit, Send(kit, who, Guid.NewGuid(), [Add(id, "Milk"), Tick(id, "", true), Tick(id, "", false)]));
        Assert.Equal(["done", "done", "done"], States(sent.Body));
        Assert.False(await DoneAsync(db, id));
        Assert.Equal("Milk", await db.ScalarAsync<string>("select title from sk_items where id = $1", id));
    }

    // ---- what the app is told ----

    [Fact]
    public void The_time_of_the_device_counts_unless_it_is_older_than_7_days_or_ahead()
    {
        var now = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        (DateTimeOffset, bool) Of(TimeSpan from) => OfflineSets.TimeOf((now + from).ToString("O"), now);
        Assert.Equal((now - TimeSpan.FromDays(6), false), Of(-TimeSpan.FromDays(6)));
        Assert.Equal((now, true), Of(-TimeSpan.FromDays(7.01)));
        Assert.Equal((now, false), Of(TimeSpan.FromSeconds(90)));          // a clock that runs a little fast counts as now
        Assert.Equal((now, true), Of(TimeSpan.FromHours(1)));
        Assert.Equal((now, true), OfflineSets.TimeOf("not a time", now));
    }

    [Fact]
    public async Task The_app_gets_the_envelope_in_the_order_of_the_batch_and_the_base_checks_the_limits()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var probe = new OfflineProbe();
        probe.Rows.Add(new OfflineRow("r1", "One") { Version = "7", Mark = "due-1", Fields = new Dictionary<string, string> { ["de"] = "Haus", ["secret"] = "not declared" } });
        probe.Rows.Add(new OfflineRow("r2", new string('x', 3000)));
        probe.Rows.Add(new OfflineRow("r1", "the same id again"));
        for (var i = 0; i < 600; i++) probe.Rows.Add(new OfflineRow("n" + i, "n"));
        var set = new OfflineSet("probe", "/probe", "nav.items", typeof(ProbeRows)) { Actions = [new("say", typeof(ProbeAct))], Fields = ["de"] };
        await using var kit = await StartAsync(db, o => o with { Offline = [set] }, b => { b.Services.AddSingleton(probe); b.Services.AddSingleton<ProbeRows>(); b.Services.AddSingleton<ProbeAct>(); });
        var who = await kit.AddPersonAsync("Ann", "member", "en");

        var read = await Json(kit, Read(kit, who, Guid.NewGuid(), "probe"));
        var rows = read.Body.GetProperty("rows").EnumerateArray().ToArray();
        Assert.Equal(500, rows.Length);
        Assert.DoesNotContain(rows, r => r.GetProperty("id").GetString() == "r2");          // over 2 KB
        Assert.Equal(["de"], rows[0].GetProperty("fields").EnumerateObject().Select(f => f.Name).ToArray());

        var (first, second, third) = (Ids.New(), Ids.New(), Ids.New());
        var at = DateTimeOffset.UtcNow.AddDays(-2);
        var sent = await Json(kit, Send(kit, who, Guid.NewGuid(),
        [
            new { id = first, name = "say", at = at.ToString("O"), row = "r1", version = "7", mark = "due-1", input = new { text = "a" } },
            new { id = second, name = "say", at = DateTimeOffset.UtcNow.AddDays(-9).ToString("O"), row = "r1", version = "6", input = new { text = "b" } },
            new { id = third, name = "say", row = "nowhere", input = new { text = "c" } },
            new { id = Ids.New(), name = "say", input = new { text = new string('y', 1100) } },
            new { id = Ids.New(), name = "delete", input = new { text = "d" } },
        ], set: "probe"));
        Assert.Equal(["done", "done", "done", "dropped", "dropped"], States(sent.Body));
        Assert.Equal(["a", "b", "c"], probe.Calls.Select(c => c.Text).ToArray());
        var (one, two, three) = (probe.Calls[0].Call, probe.Calls[1].Call, probe.Calls[2].Call);
        Assert.Equal((first, false, "r1", "due-1", true, "7"), (one.Id, one.TimeReplaced, one.Row, one.Mark, one.VersionMatches, one.RowVersion));
        Assert.Equal(at.ToUnixTimeSeconds(), one.At.ToUnixTimeSeconds());
        Assert.Equal((second, true, false, "7"), (two.Id, two.TimeReplaced, two.VersionMatches, two.RowVersion));
        Assert.Equal((third, false, (string?)null), (three.Id, three.VersionMatches, three.RowVersion));
    }

    // ---- sizes and how many ----

    [Fact]
    public async Task Sizes_are_counted_as_the_device_counts_them_in_plain_UTF_8()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var probe = new OfflineProbe();
        probe.Rows.Add(new OfflineRow("cyrillic", new string('ж', 900)));
        probe.Rows.Add(new OfflineRow("japanese", new string('あ', 600)));
        probe.Rows.Add(new OfflineRow("emoji", string.Concat(Enumerable.Repeat("😀", 400))));
        probe.Rows.Add(new OfflineRow("over", new string('あ', 700)));
        var set = new OfflineSet("probe", "/probe", "nav.items", typeof(ProbeRows)) { Actions = [new("say", typeof(ProbeAct))] };
        await using var kit = await StartAsync(db, o => o with { Offline = [set] }, b => { b.Services.AddSingleton(probe); b.Services.AddSingleton<ProbeRows>(); b.Services.AddSingleton<ProbeAct>(); });
        var who = await kit.AddPersonAsync("Ann", "member", "en");

        var read = await Json(kit, Read(kit, who, Guid.NewGuid(), "probe"));
        Assert.Equal(["cyrillic", "japanese", "emoji"], read.Body.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("id").GetString()).ToArray());

        object Say(string text) => new { id = Ids.New(), name = "say", input = new { text } };
        // {"text":"..."} is 11 bytes and the text: 1024 is the most on the device and here
        string[] texts = [new('ж', 200), new('あ', 200), string.Concat(Enumerable.Repeat("😀", 200)), new('あ', 337), new('a', 1013), new('a', 1014), new('あ', 338), new('"', 507)];
        var sent = await Json(kit, Send(kit, who, Guid.NewGuid(), [.. texts.Select(Say)], set: "probe"));
        Assert.Equal(["done", "done", "done", "done", "done", "dropped", "dropped", "dropped"], States(sent.Body));
        Assert.Equal("too large", sent.Body.GetProperty("answers")[5].GetProperty("why").GetString());

        // a whole batch of the longest of everything fits the body of one POST
        var wide = new string('あ', 200);
        var batch = Enumerable.Range(0, OfflineDoors.MostActions)
            .Select(_ => (object)new { id = Ids.New(), name = "say", at = DateTimeOffset.UtcNow.ToString("O"), row = wide, version = wide[..100], mark = wide, input = new { text = new string('あ', 337) } }).ToArray();
        var full = await Json(kit, Send(kit, who, Guid.NewGuid(), batch, set: "probe"));
        Assert.Equal(HttpStatusCode.OK, full.Status);
        Assert.All(States(full.Body), s => Assert.Equal("done", s));
    }

    [Fact]
    public async Task Past_300_actions_a_minute_a_person_waits_and_loses_nothing()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var ann = await kit.AddPersonAsync("Ann", "member", "en");
        var bob = await kit.AddPersonAsync("Bob", "member", "en");
        var device = Guid.NewGuid();
        // refused actions count too
        object[] Refused(int n) => [.. Enumerable.Range(0, n).Select(_ => (object)new { id = Ids.New(), name = "nothing" })];
        foreach (var n in new[] { 100, 100, 99 }) Assert.Equal(n, States((await Json(kit, Send(kit, ann, device, Refused(n)))).Body).Length);

        object[] two = [Add(Ids.New(), "Milk"), Add(Ids.New(), "Bread")];
        var part = await Json(kit, Send(kit, ann, device, two));          // what still fits runs, the rest is not answered
        Assert.Equal(HttpStatusCode.OK, part.Status);
        Assert.Equal(["done"], States(part.Body));
        var response = await kit.Client.SendAsync(Send(kit, ann, device, two), Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.True(int.Parse(response.Headers.GetValues("Retry-After").Single(), System.Globalization.CultureInfo.InvariantCulture) is > 0 and <= 60);
        Assert.Equal(1, await ItemsAsync(db));
        Assert.Equal(["done"], States((await Json(kit, Send(kit, bob, Guid.NewGuid(), [Add(Ids.New(), "Jam")]))).Body));          // per person

        kit.Accounts.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(["done", "done"], States((await Json(kit, Send(kit, ann, device, two))).Body));
        Assert.Equal(3, await ItemsAsync(db));
    }

    // ---- what stops the start ----

    private static string Refused(Func<BaseAppOptions, BaseAppOptions> change) =>
        Assert.Throws<InvalidOperationException>(() => StartAppHost.Build([], b =>
        {
            b.Configuration["BASE_DB"] = "Host=127.0.0.1;Database=none;Username=none;Password=none";
            b.Configuration["BASE_SECRET_KEY"] = TestKeys.Key;
            b.WebHost.UseTestServer();
            b.Services.AddSingleton(new OfflineProbe());
            foreach (var t in new[] { typeof(ProbeRows), typeof(ProbeAct), typeof(DeleteProbe), typeof(DangerousProbe), typeof(SecretProbe), typeof(TransientProbe), typeof(OutsideProbe), typeof(NoUndoProbe), typeof(SecretRows), typeof(StepUpProbe), typeof(GoesOutProbe),
                typeof(AdminProbe), typeof(AdminRows), typeof(RemoveProbe), typeof(ClearProbe), typeof(DropProbe), typeof(EmptyProbe), typeof(DiscardProbe) })
                b.Services.AddSingleton(t);
        }, change)).Message;

    private static OfflineSet Probe(Type? read = null, Type? act = null) => new("probe", "/probe", "nav.items", read ?? typeof(ProbeRows)) { Actions = [new("say", act ?? typeof(ProbeAct))] };

    [Fact]
    public void The_start_fails_for_a_service_that_deletes_is_dangerous_goes_outside_or_is_sensitive()
    {
        Assert.Contains("it deletes", Refused(o => o with { Offline = [Probe(act: typeof(DeleteProbe))] }));
        Assert.Contains("danger is Dangerous", Refused(o => o with { Offline = [Probe(act: typeof(DangerousProbe))] }));
        Assert.Contains("Secret", Refused(o => o with { Offline = [Probe(act: typeof(SecretProbe))] }));
        Assert.Contains("Transient", Refused(o => o with { Offline = [Probe(act: typeof(TransientProbe))] }));
        Assert.Contains("Op.Write", Refused(o => o with { Offline = [Probe(act: typeof(OutsideProbe))] }));
        Assert.Contains("danger is Dangerous", Refused(o => o with { Offline = [Probe(act: typeof(NoUndoProbe))] }));
        Assert.Contains("step-up", Refused(o => o with { Offline = [Probe(act: typeof(StepUpProbe))] }));
        Assert.Contains("GoesOut", Refused(o => o with { Offline = [Probe(act: typeof(GoesOutProbe))] }));
        Assert.Contains("Secret", Refused(o => o with { Offline = [Probe(read: typeof(SecretRows))] }));
        Assert.Contains("Op.Read", Refused(o => o with { Offline = [Probe(read: typeof(ProbeAct))] }));
        Assert.Contains("area is Admin", Refused(o => o with { Offline = [Probe(act: typeof(AdminProbe))] }));
        Assert.Contains("area is Admin", Refused(o => o with { Offline = [Probe(read: typeof(AdminRows))] }));
        foreach (var named in new[] { typeof(RemoveProbe), typeof(ClearProbe), typeof(DropProbe), typeof(EmptyProbe), typeof(DiscardProbe) })
            Assert.Contains("it deletes", Refused(o => o with { Offline = [Probe(act: named)] }));
        Assert.Contains("not a registered service", Refused(o => o with { Offline = [Probe(act: typeof(OfflineTests))] }));
    }

    [Fact]
    public void The_start_fails_for_too_many_sets_and_for_larger_limits()
    {
        OfflineSet Named(int i) => new("set" + i, "/set" + i, "nav.items", typeof(ProbeRows));
        Assert.Contains("at most 3", Refused(o => o with { Offline = [Named(1), Named(2), Named(3), Named(4)] }));
        Assert.Contains("Days", Refused(o => o with { Offline = [Probe() with { Days = 8 }] }));
        Assert.Contains("MaxRows", Refused(o => o with { Offline = [Probe() with { MaxRows = 501 }] }));
        Assert.Contains("RowBytes", Refused(o => o with { Offline = [Probe() with { RowBytes = 4096 }] }));
        Assert.Contains("only the kind List", Refused(o => o with { Offline = [Probe() with { Kind = OfflineKind.Files }] }));
        Assert.Contains("plain path", Refused(o => o with { Offline = [Probe() with { Page = "/probe/{id}" }] }));
        Assert.Contains("twice", Refused(o => o with { Offline = [Probe(), Probe()] }));
        Assert.Contains("no text", Refused(o => o with { Offline = [Probe() with { TitleKey = "nowhere.title" }] }));
    }

    // ---- the page, the shell, the worker ----

    [Fact]
    public async Task The_page_works_without_script_and_only_an_app_with_sets_carries_the_offline_element()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var who = await kit.AddPersonAsync("Ann", "member", "en");
        var item = await ItemAsync(db, who.Id, "Milk <b>");

        var (page, html) = await kit.VisitAsync("/quick-list", who);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains($"<b-offline data-sets=\"quick\" data-person=\"{who.Id:D}\">", html);
        Assert.Contains("<b-offlinelist", html);
        Assert.Contains("Milk &lt;b&gt;", html);
        Assert.Contains("/c/Offline.js", html);
        Assert.Contains("<b-offline ", (await kit.VisitAsync("/", who)).Html);          // every page of the app

        var tick = await kit.SendFormAsync("/quick-list", who, ("act", "tick"), ("row", item.ToString("D")), ("version", await VersionAsync(db, item)), ("mark", ""), ("done", "true"));
        Assert.Equal(HttpStatusCode.SeeOther, tick.Response.StatusCode);
        Assert.True(await DoneAsync(db, item));
        // a ticked row is shown (the kit hides every div of the class "done")
        Assert.Contains("<div class=\"row wrap ticked\">", (await kit.VisitAsync("/quick-list", who)).Html);
        var add = await kit.SendFormAsync("/quick-list", who, ("act", "add"), ("text", "true"));
        Assert.Equal(HttpStatusCode.SeeOther, add.Response.StatusCode);
        Assert.Equal(1, await db.ScalarAsync<long>("select count(*) from sk_items where title = 'true'"));
        var noToken = await kit.Client.SendAsync(kit.Post("/quick-list", who, null, [new("act", "add"), new("text", "x")]), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, noToken.StatusCode);
    }

    [Fact]
    public async Task An_app_without_sets_is_as_before()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var who = await kit.AddPersonAsync("Ann", "member", "en");
        var (_, html) = await kit.VisitAsync("/", who);
        Assert.DoesNotContain("b-offline", html);
        Assert.DoesNotContain("Offline.js", html);
        var worker = await kit.Client.GetStringAsync("/sw.js", Ct);
        Assert.DoesNotContain("LISTS", worker);
        Assert.DoesNotContain("shell/", worker);
        Assert.DoesNotContain("base-offline", worker);
        Assert.Equal(HttpStatusCode.NotFound, (await kit.Client.SendAsync(kit.Get("/api/offline/quick", who.Token), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await kit.VisitAsync("/quick-list", who)).Response.StatusCode);
    }

    [Fact]
    public async Task The_shell_is_a_file_of_the_build_without_a_person_a_token_or_a_row()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var who = await kit.AddPersonAsync("Ann", "member", "en");
        await ItemAsync(db, who.Id, "Only for Ann");

        var worker = await kit.Client.GetStringAsync("/sw.js", Ct);
        Assert.Contains("\"/quick-list\":{\"set\":\"quick\",\"days\":7,\"shells\":{\"de\":\"/a/", worker);
        Assert.Contains("url.search === '' && LISTS[url.pathname]", worker);          // only the declared address
        var shells = System.Text.RegularExpressions.Regex.Matches(worker, "/a/[0-9a-f]+/shell/quick\\.(de|en)\\.[0-9a-f]+\\.html").Select(m => m.Value).Distinct().ToArray();
        Assert.Equal(2, shells.Length);
        var precache = System.Text.RegularExpressions.Regex.Match(worker, "const PRECACHE = \\[(.*)\\];").Groups[1].Value;
        foreach (var file in precache.Split(", ").Select(p => p.Trim('\'')))
        {
            Assert.True(file == "/offline.html" || file.StartsWith("/a/", StringComparison.Ordinal), file);          // SEC-08: only files of the build
            Assert.Equal(HttpStatusCode.OK, (await kit.Client.GetAsync(file, Ct)).StatusCode);
        }
        Assert.Contains("offline-core.js", precache);
        Assert.Contains("OfflineList.js", precache);

        var url = shells.Single(s => s.Contains(".en."));
        var anonymous = await kit.Client.GetAsync(url, Ct);
        var signedIn = await kit.Client.SendAsync(kit.Get(url, who.Token), Ct);
        var html = await anonymous.Content.ReadAsStringAsync(Ct);
        Assert.Equal(html, await signedIn.Content.ReadAsStringAsync(Ct));
        Assert.Contains("immutable", anonymous.Headers.CacheControl!.ToString());
        Assert.NotEmpty(anonymous.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("data-shell", html);
        Assert.Contains("<h1 class=\"page-title\">", html);
        foreach (var nothing in new[] { "Only for Ann", who.FormToken, who.Id.ToString("D"), "name=\"_token\"", "data-person", "Ann" })
            Assert.DoesNotContain(nothing, html);
    }

    [Fact]
    public async Task Both_addresses_of_a_set_are_on_the_list_of_the_doors()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAsync(db);
        var options = kit.App.Services.GetRequiredService<BaseAppOptions>();
        var mapped = kit.App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api/offline/", StringComparison.Ordinal))
            .Select(e => e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Single() + " " + e.RoutePattern.RawText).Order().ToArray();
        Assert.Equal(["GET /api/offline/quick", "POST /api/offline/quick"], mapped);
        Assert.Equal(mapped, RawDoors.Of(options).Where(d => d.Path.StartsWith("/api/offline/", StringComparison.Ordinal)).Select(d => d.Method + " " + d.Path).Order().ToArray());
        Assert.Throws<InvalidOperationException>(() => RawDoors.Check(options with { RawDoors = [new RawDoor("POST", "/api/offline/quick", DoorProof.None)] }));
    }
}

// ---- made-up services of the tests ----

internal sealed class OfflineProbe
{
    public List<OfflineRow> Rows { get; } = [];
    public List<(OfflineCall Call, string Text)> Calls { get; } = [];
}

internal sealed record ProbeNote(string Text);

internal sealed class ProbeRows(OfflineProbe probe) : Service<None, IReadOnlyList<OfflineRow>>
{
    public override ServiceInfo Info => new(Op.Read, "items.read");
    protected override ValueTask<Result<IReadOnlyList<OfflineRow>>> Run(Call<None> c) => ValueTask.FromResult<Result<IReadOnlyList<OfflineRow>>>(probe.Rows);
}

internal class ProbeAct(OfflineProbe probe) : Service<OfflineInput<ProbeNote>, OfflineAnswer>
{
    public override ServiceInfo Info => new(Op.Write, "items.write");
    protected override ValueTask<Result<OfflineAnswer>> Run(Call<OfflineInput<ProbeNote>> c)
    {
        probe.Calls.Add((c.In.Call, c.In.Input.Text));
        return ValueTask.FromResult<Result<OfflineAnswer>>(OfflineAnswer.Done);
    }
}

internal sealed class DeleteProbe(OfflineProbe probe) : ProbeAct(probe);

internal sealed class RemoveProbe(OfflineProbe probe) : ProbeAct(probe);

internal sealed class ClearProbe(OfflineProbe probe) : ProbeAct(probe);

internal sealed class DropProbe(OfflineProbe probe) : ProbeAct(probe);

internal sealed class EmptyProbe(OfflineProbe probe) : ProbeAct(probe);

internal sealed class DiscardProbe(OfflineProbe probe) : ProbeAct(probe);

internal sealed class AdminProbe(OfflineProbe probe) : ProbeAct(probe)
{
    public override ServiceInfo Info => new(Op.Write, "items.write", Area.Admin);
}

internal sealed class AdminRows(OfflineProbe probe) : Service<None, IReadOnlyList<OfflineRow>>
{
    public override ServiceInfo Info => new(Op.Read, "items.read", Area.Admin);
    protected override ValueTask<Result<IReadOnlyList<OfflineRow>>> Run(Call<None> c) => ValueTask.FromResult<Result<IReadOnlyList<OfflineRow>>>(probe.Rows);
}

internal sealed class DangerousProbe(OfflineProbe probe) : ProbeAct(probe)
{
    public override ServiceInfo Info => new(Op.Write, "items.write") { Danger = Danger.Dangerous };
}

internal sealed class NoUndoProbe(OfflineProbe probe) : ProbeAct(probe)
{
    public override ServiceInfo Info => new(Op.Write, "items.write") { Danger = Danger.Dangerous, NoUndo = true };
}

internal sealed class SecretProbe(OfflineProbe probe) : ProbeAct(probe)
{
    public override ServiceInfo Info => new(Op.Write, "items.write") { Secret = true };
}

internal sealed class TransientProbe(OfflineProbe probe) : ProbeAct(probe)
{
    public override ServiceInfo Info => new(Op.Write, "items.write") { Transient = true };
}

internal sealed class OutsideProbe(OfflineProbe probe) : ProbeAct(probe)
{
    public override ServiceInfo Info => new(Op.Execute, "items.write");
}

internal sealed class StepUpProbe(OfflineProbe probe) : ProbeAct(probe)
{
    public override ServiceInfo Info => new(Op.Write, "items.write") { StepUp = "probe.act" };
}

internal sealed class GoesOutProbe(OfflineProbe probe) : ProbeAct(probe)
{
    public override ServiceInfo Info => new(Op.Write, "items.write") { GoesOut = true };
}

internal sealed class SecretRows(OfflineProbe probe) : Service<None, IReadOnlyList<OfflineRow>>
{
    public override ServiceInfo Info => new(Op.Read, "items.read") { Secret = true };
    protected override ValueTask<Result<IReadOnlyList<OfflineRow>>> Run(Call<None> c) => ValueTask.FromResult<Result<IReadOnlyList<OfflineRow>>>(probe.Rows);
}
