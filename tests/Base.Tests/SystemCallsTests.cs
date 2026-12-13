using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;

namespace Base.Tests;

/// <summary>
/// A service run outside a request (decision 724, SVC-01): the same pipeline as a request, a person read fresh, the gate inside a write, and what a job never runs. On a real test database
/// (a database test that is skipped is not run: use tools/check.sh or scripts/test.sh).
/// </summary>
public sealed class SystemCallsTests
{
    private sealed class SysWrite : Service<string, int>
    {
        public override ServiceInfo Info => ServiceInfo.System(Op.Write);
        protected override ValueTask<Result<int>> Run(Call<string> c) => Add(c, "sys:" + c.In);
    }

    private sealed class SysDangerous : Service<string, int>
    {
        public override ServiceInfo Info => ServiceInfo.System(Op.Write) with { Danger = Danger.Dangerous };
        protected override ValueTask<Result<int>> Run(Call<string> c) => Add(c, "must not run");
    }

    private sealed class SysRead : Service<None, long>
    {
        public override ServiceInfo Info => ServiceInfo.System(Op.Read);
        protected override async ValueTask<Result<long>> Run(Call<None> c) => (await c.Sql.QueryAsync("select count(*) from jt", static r => r.GetInt64(0), c.Ct))[0];
    }

    private sealed class SysShortInput : Service<string, int>
    {
        public override ServiceInfo Info => ServiceInfo.System(Op.Write);
        protected override Error? Validate(string input) => input.Length < 3 ? Error.Invalid("too_short", "Too short.") : null;
        protected override ValueTask<Result<int>> Run(Call<string> c) => Add(c, "must not run");
    }

    private sealed class UserWrite(Danger? danger = null, string? stepUp = null, bool spends = false, bool secret = false) : Service<string, string>
    {
        public override ServiceInfo Info
        {
            get
            {
                var i = new ServiceInfo(Op.Write, "jt.write") { StepUp = stepUp, SpendsProof = spends, Secret = secret };
                return danger is { } d ? i with { Danger = d } : i;
            }
        }

        protected override async ValueTask<Result<string>> Run(Call<string> c)
        {
            await c.Tx.ExecAsync("insert into jt (n) values ($1)", c.Ct, "user:" + c.In);
            return c.Caller.Role + "/" + c.Caller.Via + "/" + c.Caller.SessionId;
        }
    }

    private sealed class UserRead : Service<None, string>
    {
        public override ServiceInfo Info => new(Op.Read, "jt.write");
        protected override ValueTask<Result<string>> Run(Call<None> c) => ValueTask.FromResult<Result<string>>(c.Caller.Role + "/" + c.Caller.Via + "/" + c.Caller.Name);
    }

    private sealed class UserOnly : Service<None, None>
    {
        public override ServiceInfo Info => new(Op.Read, "other.read");
        protected override ValueTask<Result<None>> Run(Call<None> c) => ValueTask.FromResult<Result<None>>(new None());
    }

    private sealed class PublicRead : Service<None, None>
    {
        public override ServiceInfo Info => ServiceInfo.Public(Op.Read);
        protected override ValueTask<Result<None>> Run(Call<None> c) => ValueTask.FromResult<Result<None>>(new None());
    }

    private static async ValueTask<Result<int>> Add(Call<string> c, string what)
    {
        await c.Tx.ExecAsync("insert into jt (n) values ($1)", c.Ct, what);
        return 1;
    }

    /// <summary>Reads the person as the real reader does, then lets the test change the person before the write's gate looks (the race the gate is for).</summary>
    private sealed class Racing(IJobCallerReader inner, Func<Task> between) : IJobCallerReader
    {
        public async ValueTask<Caller?> ReadAsync(SqlScope sql, Guid personId, CancellationToken ct)
        {
            var caller = await inner.ReadAsync(sql, personId, ct);
            await between();
            return caller;
        }
    }

    private static readonly Dictionary<string, string[]> Roles = new() { ["member"] = ["jt.write"], ["viewer"] = [] };

    private sealed class Kit(TestDb db, TestAccounts acc)
    {
        public SessionAccess Access { get; } = new(acc.Sessions, acc.Audit);
        public DataSources Data { get; } = new(db.Data, db.Data);

        public SystemCalls Calls(IJobCallerReader? reader = null) => new(Data, Access, Access, new Permissions(Roles), acc.Clock, null, reader ?? Access);

        public async Task<Guid> PersonAsync(string name, string role) =>
            (await acc.Users.CreateAsync(name, "!no-password-matches-this", "made-up-secret", confirmed: true, [], [role], replacePending: false, TestContext.Current.CancellationToken)).Id;

        public Task<long> RowsAsync(string like) => db.ScalarAsync<long>("select count(*) from jt where n like $1", like);
    }

    private static async Task<(TestDb Db, Kit Kit)> StartAsync()
    {
        var db = await TestDb.CreateAsync();
        await db.ExecAsync("create table jt (n text)");
        return (db, new Kit(db, new TestAccounts(db)));
    }

    [Fact]
    public async Task A_system_service_runs_through_the_pipeline_a_write_commits_a_read_reads_and_a_wrong_input_never_asks_the_database()
    {
        var (db, kit) = await StartAsync();
        await using var _ = db;
        var ct = TestContext.Current.CancellationToken;
        var calls = kit.Calls();
        Assert.True((await calls.RunAsync(new SysWrite(), "a", ct)).Ok);
        Assert.Equal(1L, (await calls.RunAsync(new SysRead(), default, ct)).Value);
        Assert.Equal(1L, await kit.RowsAsync("sys:%"));
        var wrong = await calls.RunAsync(new SysShortInput(), "x", ct);
        Assert.Equal("too_short", wrong.Error!.Code);
        Assert.Equal(1L, await kit.RowsAsync("%"));
    }

    [Fact]
    public async Task A_job_runs_a_service_as_the_person_with_the_role_they_have_now_and_no_session()
    {
        var (db, kit) = await StartAsync();
        await using var _ = db;
        var ct = TestContext.Current.CancellationToken;
        var mia = await kit.PersonAsync("mia", "member");
        var calls = kit.Calls();
        Assert.Equal($"member/Job/{Guid.Empty}", (await calls.RunAsAsync(mia, new UserWrite(), "x", ct)).Value);
        Assert.Equal(1L, await kit.RowsAsync("user:%"));
        Assert.Equal("member/Job/mia", (await calls.RunAsAsync(mia, new UserRead(), default, ct)).Value);

        // the role is read at every call: a person who was made a viewer is a viewer for the next job, and the permission table says no
        await db.ExecAsync("update users set roles = array['viewer'] where id = $1", mia);
        var demoted = await calls.RunAsAsync(mia, new UserRead(), default, ct);
        Assert.Equal(ErrorKind.Forbidden, demoted.Error!.Kind);
        Assert.Equal("forbidden", demoted.Error.Code);
        Assert.Equal(1L, await kit.RowsAsync("user:%"));
    }

    [Fact]
    public async Task A_person_who_is_gone_or_blocked_is_not_run_as_and_a_person_who_changes_between_the_read_and_the_write_stops_the_write()
    {
        var (db, kit) = await StartAsync();
        await using var _ = db;
        var ct = TestContext.Current.CancellationToken;
        var calls = kit.Calls();
        Assert.Equal("job.person_gone", (await calls.RunAsAsync(Guid.NewGuid(), new UserWrite(), "x", ct)).Error!.Code);          // no such person

        var blocked = await kit.PersonAsync("bo", "member");
        await db.ExecAsync("update users set state = 'blocked' where id = $1", blocked);
        Assert.Equal("job.person_gone", (await calls.RunAsAsync(blocked, new UserWrite(), "x", ct)).Error!.Code);
        var removed = await kit.PersonAsync("rem", "member");
        await db.ExecAsync("delete from users where id = $1", removed);
        Assert.Equal("job.person_gone", (await calls.RunAsAsync(removed, new UserWrite(), "x", ct)).Error!.Code);
        Assert.Equal(0L, await kit.RowsAsync("%"));

        // the gate inside the write: the person is blocked, deleted or demoted after the read and before the write
        foreach (var change in new[] { "update users set state = 'blocked' where id = $1", "delete from users where id = $1", "update users set roles = array['viewer'] where id = $1" })
        {
            var p = await kit.PersonAsync("p" + Guid.NewGuid().ToString("N")[..6], "member");
            var racing = kit.Calls(new Racing(kit.Access, () => db.ExecAsync(change, p)));
            var result = await racing.RunAsAsync(p, new UserWrite(), "x", ct);
            Assert.Equal(ErrorKind.Unauthorized, result.Error!.Kind);
            Assert.Equal(0L, await kit.RowsAsync("%"));
        }
    }

    [Fact]
    public async Task A_job_never_runs_a_dangerous_service_a_step_up_a_proof_or_a_secret_and_nothing_is_written()
    {
        var (db, kit) = await StartAsync();
        await using var _ = db;
        var ct = TestContext.Current.CancellationToken;
        var mia = await kit.PersonAsync("mia", "member");
        var calls = kit.Calls();
        foreach (var refused in new Service<string, string>[]
        {
            new UserWrite(danger: Danger.Dangerous), new UserWrite(danger: Danger.Critical), new UserWrite(stepUp: "things.delete"), new UserWrite(stepUp: "things.delete", spends: true), new UserWrite(secret: true),
        })
        {
            var result = await calls.RunAsAsync(mia, refused, "x", ct);
            Assert.Equal("job.refused", result.Error!.Code);
            Assert.Equal(ErrorKind.Forbidden, result.Error.Kind);
        }
        Assert.Equal("job.refused", (await calls.RunAsync(new SysDangerous(), "x", ct)).Error!.Code);
        Assert.Equal(0L, await kit.RowsAsync("%"));

        // a service of another area is no job's: a system service is not run as a person, a person's service not as the system, a public one by neither
        Assert.Equal("job.refused", (await calls.RunAsAsync(mia, new SysWrite(), "x", ct)).Error!.Code);
        Assert.Equal("job.refused", (await calls.RunAsync(new UserRead(), default, ct)).Error!.Code);
        Assert.Equal("job.refused", (await calls.RunAsync(new PublicRead(), default, ct)).Error!.Code);
        Assert.Equal("job.refused", (await calls.RunAsAsync(mia, new PublicRead(), default, ct)).Error!.Code);
        Assert.Equal(ErrorKind.Forbidden, (await calls.RunAsAsync(mia, new UserOnly(), default, ct)).Error!.Kind);          // the permission of the role counts as in a request
        Assert.Equal(0L, await kit.RowsAsync("%"));
    }

    [Fact]
    public async Task A_caller_that_came_as_a_job_is_refused_the_same_steps_by_the_request_scope_itself_and_no_session_confirms_it()
    {
        var (db, kit) = await StartAsync();
        await using var _ = db;
        var ct = TestContext.Current.CancellationToken;
        var mia = await kit.PersonAsync("mia", "member");
        var job = (await kit.Access.ReadAsync(new SqlScope(db.Data), mia, ct))!;
        Assert.Equal(Via.Job, job.Via);
        Assert.Null(job.ConfirmedAt);
        foreach (var service in new Service<string, string>[] { new UserWrite(danger: Danger.Dangerous), new UserWrite(stepUp: "things.delete"), new UserWrite(stepUp: "things.delete", spends: true) })
        {
            await using var scope = new RequestScope(kit.Data, kit.Access, kit.Access, new Permissions(Roles), TimeProvider.System);
            scope.UseCaller(job);
            Assert.Equal("job.refused", (await scope.Run(service, "x", ct)).Error!.Code);
        }
        Assert.Equal(0L, await kit.RowsAsync("%"));
        // and the gate of the sessions never lets a job's caller through on a session: a job with a made-up person holds for nothing
        await using var tx = await SqlTx.BeginAsync(db.Data, ct);
        Assert.True(await kit.Access.HoldsAsync(tx, job, ct));
        Assert.False(await kit.Access.HoldsAsync(tx, job with { UserId = Guid.NewGuid() }, ct));
        Assert.False(await kit.Access.HoldsAsync(tx, job with { Role = "viewer" }, ct));
        await tx.RollbackAsync();
    }
}
