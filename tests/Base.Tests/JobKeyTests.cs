using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>The key of a job (decision 995): the server writes the whole state, the same nodes for every state, encoded, with the session's token and only addresses of this server; the script's plan in node.</summary>
public partial class JobKeyTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Catalogue).Assembly);

    private static string Render(JobKeyState state, Func<JobKey, JobKey>? with = null)
    {
        var key = new JobKey("/apps/x/update", "catalog.live.jobkey.update") { Id = "job-x", State = state, Source = "/parts/jobs", Stream = "/api/live/jobs", Region = "jobs", Fields = [("app", "a<b>\"")] };
        if (with is not null) key = with(key);
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "tok-123", null, null);
        key.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static readonly (string Name, JobKeyState State)[] All =
    [
        ("ready", JobKeyState.Ready), ("waiting", JobKeyState.Waiting), ("running", JobKeyState.Running(42)), ("running", JobKeyState.Running()), ("done", JobKeyState.Done()),
        ("done", JobKeyState.Done(href: "/apps/x")), ("back", JobKeyState.RolledBack()), ("failed", JobKeyState.Failed("err.failed")), ("locked", JobKeyState.Locked("catalog.live.jobkey.locked")),
    ];

    [GeneratedRegex("<([a-z][a-z0-9-]*)")]
    private static partial Regex Element();

    [Fact]
    public void Every_state_writes_the_same_nodes_the_token_and_the_encoded_field()
    {
        var skeleton = Element().Matches(Render(JobKeyState.Ready)).Select(m => m.Value).ToArray();
        foreach (var (name, state) in All)
        {
            var html = Render(state);
            Assert.StartsWith("<b-jobkey class=\"jk\" id=\"job-x\" data-state=\"" + name + "\"", html);
            Assert.Contains("tok-123", html);
            Assert.Contains("value=\"a&lt;b&gt;&quot;\"", html);
            Assert.Contains("aria-live=\"polite\"", html);
            // only the icons differ inside: the elements the script writes into are the same
            Assert.Equal(skeleton, Element().Matches(html).Select(m => m.Value).ToArray());
        }
    }

    [Fact]
    public void A_total_is_shown_from_two_jobs_on()
    {
        string Of(int step, int of) => Render(JobKeyState.Running(10, step: step, of: of), k => new JobKey("/all", "catalog.live.jobkey.all") { Counts = true, State = k.State });
        Assert.Contains("<span class=\"jk-of\" hidden>", Of(0, 1));
        Assert.Contains("<span class=\"jk-of\">0 of 2", Of(0, 2));
    }

    [Fact]
    public void A_state_says_what_it_is()
    {
        var running = Render(JobKeyState.Running(42));
        Assert.Contains("role=\"progressbar\"", running);
        Assert.Contains("aria-valuenow=\"42\"", running);
        Assert.Contains("dial-p-42", running);
        Assert.Contains("42 %", running);
        Assert.Contains("type=\"button\"", running);
        var unknown = Render(JobKeyState.Running());
        Assert.Contains("jk-unknown", unknown);
        Assert.DoesNotContain("aria-valuenow", unknown);
        Assert.Contains("type=\"submit\"", Render(JobKeyState.Ready));
        var failed = Render(JobKeyState.Failed("err.failed"));
        Assert.Contains("type=\"submit\"", failed);
        Assert.Contains("aria-describedby=\"job-x-say\"", failed);
        Assert.Contains("Something went wrong. Please try again.</span>", failed);
        Assert.Contains("title=\"Try again\"", failed);
        Assert.Contains("<span class=\"jk-short\" aria-hidden=\"true\">Again</span>", failed);
        Assert.Contains("title=\"Only when the other update has ended\"", Render(JobKeyState.Locked("catalog.live.jobkey.locked")));
        Assert.Contains("href=\"/apps/x\"", Render(JobKeyState.Done(href: "/apps/x")));
        var tab = Render(JobKeyState.Done(href: "/apps/x", newTab: true));
        Assert.Contains("href=\"/apps/x\" target=\"_blank\" rel=\"noopener noreferrer\"", tab);
        Assert.DoesNotContain("_blank", Render(JobKeyState.Done(href: "/apps/x")));
        Assert.DoesNotContain("data-in-desk", tab);
        Assert.Contains("href=\"/apps/x\" target=\"_blank\" rel=\"noopener noreferrer\" data-in-desk=\"https://app.example.com/\"", Render(JobKeyState.Done(href: "/apps/x", newTab: true, inDesk: "https://app.example.com/")));      // decision 1049
        Assert.Throws<ArgumentException>(() => Render(JobKeyState.Done(href: "/apps/x", inDesk: "javascript:alert(1)")));
        Assert.Contains("3 of 7", Render(JobKeyState.Running(38, step: 3, of: 7), k => new JobKey("/all", "catalog.live.jobkey.all") { Counts = true, State = k.State }));
    }

    [Fact]
    public void A_question_is_a_link_over_the_page_instead_of_a_submit()
    {
        var html = Render(JobKeyState.Ready, k => new JobKey("/apps/x/update", "catalog.live.jobkey.update") { Id = "job-x", Question = "/apps/x/update/ask" });
        Assert.Contains("href=\"/apps/x/update/ask\"", html);
        Assert.Contains("data-dialog", html);
        Assert.DoesNotContain("<form", html);
    }

    [Fact]
    public void Only_addresses_of_this_server_and_a_following_key_has_an_id()
    {
        foreach (var bad in new[] { "https://example.com/x", "//example.com/x", "javascript:alert(1)" })
        {
            Assert.Throws<ArgumentException>(() => new JobKey(bad, "k"));
            Assert.Throws<ArgumentException>(() => new JobKey("/x", "k") { Source = bad });
            Assert.Throws<ArgumentException>(() => new JobKey("/x", "k") { Stream = bad });
            Assert.Throws<ArgumentException>(() => new JobKey("/x", "k") { Question = bad });
            Assert.Throws<ArgumentException>(() => JobKeyState.Done(href: bad));
        }
        Assert.Throws<InvalidOperationException>(() => Render(JobKeyState.Ready, _ => new JobKey("/x", "catalog.live.jobkey.update") { Source = "/p" }));
    }

    [Fact]
    public void The_plan_of_the_script_in_node()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("jobkey-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "JobKey", "JobKeyPlan.js"), Path.Combine(dir.FullName, "JobKeyPlan.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "job-key-plan.test.mjs"), Path.Combine(dir.FullName, "job-key-plan.test.mjs"));
            using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(node!, ["--test", "job-key-plan.test.mjs"]) { RedirectStandardOutput = true, WorkingDirectory = dir.FullName })!;
            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();
            Assert.True(proc.ExitCode == 0, output);
        }
        finally { dir.Delete(true); }
    }
}
