using System.Net;
using System.Text.Json;
using Base.Accounts;
using Base.Data;
using Base.Service;
using Base.Ui;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// The jobs with steps (decision 780), security side only: the door <c>GET /api/jobs/v1</c> needs a key that holds the scope <c>jobs</c> (no key, a wrong one, a key of another scope and a session cookie are all 401), a <c>since</c> and a <c>job</c> never
/// bring the events of another run, and everything a run reported is still there for a new store on the same database (a restart). Throwaway values only, a throwaway database.
/// </summary>
public sealed class JobRunTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(TestDb Db, StartAppKit Kit, string Key)> StartAsync()
    {
        var db = await TestDb.CreateAsync();
        var kit = await StartAppKit.StartAsync(db, options: o => o with { Connect = new ConnectOptions { Scopes = [ConnectScope.Tools, ConnectScope.Jobs] } });
        var key = ConnectRules.NewKey();
        await db.ExecAsync("insert into connected_apps (id, origin, name, return_uri, scopes, key_hash, linked_at, client_id, base_url) values ($1, 'https://hub.example', 'The hub', 'https://hub.example/back', $2, $3, now(), 'ai', 'https://app.example')",
            Guid.NewGuid(), new[] { "jobs" }, ConnectRules.Hash(key));
        return (db, kit, key);
    }

    private static HttpRequestMessage Get(string url, string? bearer, string? cookie = null)
    {
        var r = new HttpRequestMessage(HttpMethod.Get, url);
        if (bearer is not null) r.Headers.TryAddWithoutValidation("Authorization", bearer);
        if (cookie is not null) r.Headers.Add("Cookie", StartAppKit.Cookie + "=" + cookie);
        return r;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Json)> AskAsync(StartAppKit kit, string url, string? bearer)
    {
        var res = await kit.Client.SendAsync(Get(url, bearer), Ct);
        var text = await res.Content.ReadAsStringAsync(Ct);
        return (res.StatusCode, text.StartsWith('{') ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    [Fact]
    public async Task The_door_needs_a_key_with_the_scope_jobs_and_nothing_else_opens_it()
    {
        var (db, kit, key) = await StartAsync();
        await using var kitScope = kit; await using var dbScope = db;
        var runs = kit.App.Services.GetRequiredService<JobRuns>();
        var id = await runs.StartAsync("update", "Update Calendar", [new("pull", 3)], ct: Ct);
        var person = await kit.AddPersonAsync("root", "admin");
        var url = JobPaths.Events + "?job=" + id;

        Assert.Equal(HttpStatusCode.OK, (await AskAsync(kit, url, "Bearer " + key)).Status);
        foreach (var bad in new string?[] { null, "Bearer", "Bearer wrong", "Bearer " + key + "x", "Basic " + key, key })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await AskAsync(kit, url, bad)).Status);
            Assert.Equal(HttpStatusCode.Unauthorized, (await AskAsync(kit, JobPaths.Events, bad)).Status);       // the list too
        }
        // a session alone, even an admin's, opens nothing here
        var asCookie = await kit.Client.SendAsync(Get(url, null, person.Token), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, asCookie.StatusCode);
        // a valid key of ANOTHER scope is refused (and says nothing of the job)
        var other = ConnectRules.NewKey();
        await db.ExecAsync("insert into connected_apps (id, origin, name, return_uri, scopes, key_hash, linked_at, client_id, base_url) values ($1, 'https://other.example', 'Other', 'https://other.example/back', $2, $3, now(), 'ai', 'https://app.example')",
            Guid.NewGuid(), new[] { "tools" }, ConnectRules.Hash(other));
        var refused = await kit.Client.SendAsync(Get(url, "Bearer " + other), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.DoesNotContain("Update Calendar", await refused.Content.ReadAsStringAsync(Ct));
        // it only reads: no other method is a way in
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
        {
            var r = new HttpRequestMessage(method, url);
            r.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
            Assert.NotEqual(HttpStatusCode.OK, (await kit.Client.SendAsync(r, Ct)).StatusCode);
        }
        // a revoked key stops at once
        await db.ExecAsync("update connected_apps set revoked_at = now()");
        Assert.Equal(HttpStatusCode.Unauthorized, (await AskAsync(kit, url, "Bearer " + key)).Status);
    }

    [Fact]
    public async Task The_door_is_not_a_tool_of_the_ai_door()
    {
        Assert.Equal(DoorProof.Key, RawDoors.All.Single(d => d.Path == JobPaths.Events).Proof);
        Assert.DoesNotContain(typeof(JobRuns).GetMethods(), m => m.GetCustomAttributes(typeof(ToolAttribute), false).Length > 0);
    }

    [Fact]
    public async Task A_job_and_a_since_never_bring_the_events_of_another_run()
    {
        var (db, kit, key) = await StartAsync();
        await using var kitScope = kit; await using var dbScope = db;
        var runs = kit.App.Services.GetRequiredService<JobRuns>();
        var a = await runs.StartAsync("update", "Run A", [new("alpha-step")], ct: Ct);
        var b = await runs.StartAsync("update", "Run B", [new("beta-step")], ct: Ct);
        await runs.StepAsync(a, "alpha-step", "running", Ct);
        await runs.StepAsync(b, "beta-step", "running", Ct);
        await runs.ProgressAsync(b, "beta-step", 5, 10, "MB", Ct);
        Assert.False(await runs.StepAsync(a, "beta-step", "done", Ct));           // a step of another run is no step of this one: nothing is written
        Assert.Single(await runs.ReadAsync(a, 0, Ct));
        Assert.Equal(2, (await runs.ReadAsync(b, 0, Ct)).Count);

        var (status, forA) = await AskAsync(kit, JobPaths.Events + "?job=" + a + "&since=0", "Bearer " + key);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.All(forA.GetProperty("events").EnumerateArray(), e => Assert.Equal("alpha-step", e.GetProperty("step").GetString()));
        Assert.Equal(1, forA.GetProperty("events").GetArrayLength());
        // a seq of the other run (2 exists for B only) asks nothing of A
        var (_, past) = await AskAsync(kit, JobPaths.Events + "?job=" + a + "&since=1", "Bearer " + key);
        Assert.Equal(0, past.GetProperty("events").GetArrayLength());
        var (_, forB) = await AskAsync(kit, JobPaths.Events + "?job=" + b + "&since=1", "Bearer " + key);
        Assert.Equal(1, forB.GetProperty("events").GetArrayLength());
        Assert.Equal("progress", forB.GetProperty("events")[0].GetProperty("kind").GetString());
        // the list holds the runs, never their events
        var (listStatus, list) = await AskAsync(kit, JobPaths.Events + "?since=0", "Bearer " + key);
        Assert.Equal(HttpStatusCode.OK, listStatus);
        Assert.Equal(2, list.GetProperty("jobs").GetArrayLength());
        Assert.False(list.TryGetProperty("events", out _));
        // the numbers are numbers: nothing else reaches the statement, and an unknown run is a plain 404
        foreach (var bad in new[] { "since=-1", "since=1;drop", "since=x", "since=1&since=2", "job=abc", "job=-1", "job=1&job=2", "wait=x" })
            Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(kit, JobPaths.Events + "?" + bad, "Bearer " + key)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await AskAsync(kit, JobPaths.Events + "?job=999999", "Bearer " + key)).Status);
        // the events of a run are numbered from 1 within the run
        Assert.Equal(1, (await runs.ReadAsync(a, 0, Ct))[0].Seq);
        Assert.Equal(1, (await runs.ReadAsync(b, 0, Ct))[0].Seq);
    }

    [Fact]
    public async Task What_a_run_reported_is_still_there_for_a_new_store_after_a_restart()
    {
        await using var db = await TestDb.CreateAsync();
        var clock = TimeProvider.System;
        var first = new JobRuns(db.Data, clock);
        var id = await first.StartAsync("update", "Update Calendar", [new("pull", 3), new("restart", 1)], "calendar", "someone", Ct);
        await first.StepAsync(id, "pull", "running", Ct);
        await first.ProgressAsync(id, "pull", 60, 100, "MB", Ct);
        await first.StepAsync(id, "pull", "done", Ct);
        await first.StepAsync(id, "restart", "running", Ct);
        await first.GapAsync(id, "Calendar restarts", 20, Ct);
        var other = await first.StartAsync("import", "Import", [], ct: Ct);                  // running, no gap: the app stopped under it
        var done = await first.StartAsync("import", "Old import", [], ct: Ct);
        await first.EndAsync(done, "ok", Ct);

        var second = new JobRuns(db.Data, clock);                                            // the process is new, the database is the same
        var (run, view) = (await second.ReadViewAsync(id, Ct))!.Value;
        Assert.Equal("Update Calendar", run.Title);
        Assert.Equal("calendar", run.Subject);
        Assert.Equal(5, run.LastSeq);
        Assert.Equal(["pull", "restart"], run.Steps.Select(s => s.Key));
        Assert.Equal(5, view.Seq);
        Assert.Equal("Calendar restarts", view.Gap!.What);
        Assert.Equal(20, view.Gap.Seconds);
        Assert.Equal("restart", view.Current!.Key);
        Assert.Equal(0.75, view.Fraction, 3);                                                // pull whole (weight 3 of 4)
        Assert.Equal(["step", "progress", "step", "step", "gap"], (await second.ReadAsync(id, 0, Ct)).Select(e => e.Kind));
        Assert.Equal(2, (await second.ReadAsync(id, 3, Ct)).Count);                          // from its last seq it gets exactly the rest

        // the start of the new process: a run that announced its gap is continued, any other is ended as interrupted
        Assert.Equal(1, await second.MarkInterruptedAsync(ct: Ct));
        Assert.Equal("running", (await second.FindAsync(id, Ct))!.State);
        Assert.Equal("failed", (await second.FindAsync(other, Ct))!.State);
        Assert.Equal("interrupted", (await second.FindAsync(other, Ct))!.Outcome);
        Assert.True(await second.StepAsync(id, "restart", "done", Ct));
        Assert.True(await second.EndAsync(id, "ok", Ct));
        Assert.False(await second.StepAsync(id, "restart", "done", Ct));                     // an ended run takes nothing more
        Assert.False(await second.EndAsync(id, "failed", Ct));
        var (_, ended) = (await second.ReadViewAsync(id, Ct))!.Value;
        Assert.Equal("ok", ended.State);
        Assert.Null(ended.Gap);
        Assert.Equal(1.0, ended.Fraction);
        // the list moves with every event: a cursor sees only what changed after it
        var all = await second.ListAsync(0, Ct);
        Assert.Equal(3, all.Runs.Count);
        Assert.Empty((await second.ListAsync(all.Cursor, Ct)).Runs);
    }

    [Fact]
    public async Task A_run_feeds_the_activity_ring_and_a_wait_returns_when_news_comes()
    {
        await using var db = await TestDb.CreateAsync();
        var activity = new ActivityList();
        var runs = new JobRuns(db.Data, TimeProvider.System, activity);
        var person = Guid.NewGuid();
        var id = await runs.StartAsync("update", "Update Calendar", [new("pull", 1), new("restart", 1)], actor: person.ToString(), ct: Ct);
        Assert.Equal("Update Calendar", activity.For(person).Single().Label);
        Assert.Empty(activity.For(Guid.NewGuid()));                                           // the person's own run is not shown to others
        await runs.StartAsync("update", "Update Notes", [new("pull", 1)], null, "docker-app", Ct);
        Assert.DoesNotContain(activity.For(Guid.NewGuid()), a => a.Label == "Update Notes");   // a run of the app itself is not in anybody's ring
        await runs.ProgressAsync(id, "pull", 1, 2, null, Ct);
        Assert.Equal(25, activity.For(person).Single().Percent);
        var wait = runs.WaitAsync(async c => (await runs.ReadAsync(id, 1, c)) is { Count: > 0 } l ? l : null, TimeSpan.FromSeconds(10), Ct);
        await Task.Delay(100, Ct);
        Assert.False(wait.IsCompleted);
        await runs.StepAsync(id, "pull", "done", Ct);
        Assert.Single((await wait.WaitAsync(TimeSpan.FromSeconds(5), Ct))!);
        await runs.EndAsync(id, "ok", Ct);
        Assert.Empty(activity.For(person));
    }
}
