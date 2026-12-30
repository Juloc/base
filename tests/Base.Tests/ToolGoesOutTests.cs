using System.Text.Json;
using Base.Accounts;
using Base.Core;
using Base.Service;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static Base.Tests.ToolDoorTests;
using World = Base.Tests.ToolStatementTests.World;

namespace Base.Tests;

/// <summary>
/// A tool that gives something to the outside (<see cref="ServiceInfo.GoesOut"/>, decision 904) runs only when the person approved exactly these values, in no other mode; a read never goes out; the start names the write tools that say nothing although they look like it;
/// and an answer that holds text of strangers says so in the list (<see cref="ServiceInfo.ForeignText"/>, decision 905). Made-up values only.
/// </summary>
public sealed class ToolGoesOutTests
{
    // ---- the table of the gate, without a database ----

    private static Caller Who(Via via = Via.Token, bool approved = false, bool readOnly = false) =>
        new(Guid.NewGuid(), "member", "mia", "system", "auto", null, Guid.NewGuid(), "", false, Via: via, Client: "c", Approved: approved, ReadOnly: readOnly);

    private static ToolEntry Entry(Danger danger, bool goesOut = true, string? undo = null) => new("a_tool", false, Op.Write, danger, "a.write", typeof(object), "{}", null!, undo, GoesOut: goesOut);

    private const string Right = "fingerprint-of-the-approved-values", Wrong = "fingerprint-of-other-values";

    [Theory]
    [InlineData(Danger.Routine)]
    [InlineData(Danger.Dangerous)]
    public void A_tool_that_goes_out_runs_only_on_the_approval_of_exactly_these_values(Danger danger)
    {
        var hub = Who(Via.Hub, approved: true);
        var tool = Entry(danger, undo: "undo_a_tool");          // with an undo, so do_and_tell would be open to a tool that does not go out
        Assert.True(tool.AlwaysAsks);
        Assert.False(tool.MayBeFreed);
        static void Asks(GateOutcome o)
        {
            Assert.False(o.Run);
            Assert.Equal(ToolGate.ApprovalNeeded, o.Code);
            Assert.Equal(ToolGate.NeedsApprovalAlways, o.Message);          // never "or free it": nobody can
            Assert.True(o.WantsPreview);
        }

        // Read: a statement that only reads
        Asks(ToolGate.Decide(hub, tool, ToolMode.Read, Right, Right, FreedMode.Free));
        // Approved, the right fingerprint: the one way it runs
        var ok = ToolGate.Decide(hub, tool, ToolMode.Approved, Right, Right, null);
        Assert.True(ok.Run);
        Assert.Equal("approved", ok.Mode);
        // Approved, another or no fingerprint
        Assert.Equal(ToolGate.ApprovalMismatch, ToolGate.Decide(hub, tool, ToolMode.Approved, Right, Wrong, null).Code);
        Assert.Equal(ToolGate.ApprovalMismatch, ToolGate.Decide(hub, tool, ToolMode.Approved, null, Right, null).Code);
        // Approved by a card
        Asks(ToolGate.Decide(hub, tool, ToolMode.Approved, Right, Right, null, card: true));
        // Approved claimed by anybody but the hub's approved caller
        Asks(ToolGate.Decide(Who(), tool, ToolMode.Approved, Right, Right, null));
        Asks(ToolGate.Decide(Who(Via.Hub), tool, ToolMode.Approved, Right, Right, null));
        // Chat
        Asks(ToolGate.Decide(Who(Via.Hub), tool, ToolMode.Chat, null, null, FreedMode.Free));
        Asks(ToolGate.Decide(hub, tool, ToolMode.Chat, Right, Right, null));
        // Freed, free and do_and_tell, by a token and by the hub
        foreach (var caller in new[] { Who(), hub })
        {
            Asks(ToolGate.Decide(caller, tool, ToolMode.Freed, null, null, FreedMode.Free));
            Asks(ToolGate.Decide(caller, tool, ToolMode.Freed, null, null, FreedMode.DoAndTell));
        }
        // a token that only reads never writes
        Assert.Equal(ToolGate.ReadOnly, ToolGate.Decide(Who(Via.Hub, approved: true, readOnly: true), tool, ToolMode.Approved, Right, Right, null).Code);
    }

    [Fact]
    public void The_mark_changes_nothing_for_a_critical_tool_and_a_tool_that_stays_inside_is_as_before()
    {
        var hub = Who(Via.Hub, approved: true);
        foreach (var mode in Enum.GetValues<ToolMode>())
            Assert.Equal(ToolGate.CriticalTool, ToolGate.Decide(hub, Entry(Danger.Critical), mode, Right, Right, FreedMode.Free).Code);
        var inside = Entry(Danger.Routine, goesOut: false);
        Assert.False(inside.AlwaysAsks);
        Assert.True(inside.MayBeFreed);
        Assert.True(ToolGate.Decide(Who(Via.Hub), inside, ToolMode.Chat, null, null, null).Run);
        Assert.True(ToolGate.Decide(Who(), inside, ToolMode.Freed, null, null, FreedMode.Free).Run);
        Assert.True(ToolGate.Decide(hub, inside, ToolMode.Approved, Right, Right, null, card: true).Run);
        Assert.Equal(ToolGate.NeedsApproval, ToolGate.Decide(Who(), inside, ToolMode.Freed, null, null, null).Message);
    }

    // ---- the start and the list ----

    public sealed record Words(string Text);
    public sealed record Addressed(string Url);
    public sealed record Deep(string Title, List<Target>? Targets = null);
    public sealed record Target(string Name, string CallbackUrl);
    public sealed record ToSomebody(string Text, string To);
    public sealed record NearMiss(string Photo, string Ghost, string Subject, int Total);
    public sealed record ByHost(string HostName);
    public sealed record ByImage(string ImageRef);
    public sealed record ByCompose(string ComposeYaml);
    public sealed record ByPlaces(string? Endpoint = null, string? Domain = null, string? Repo = null, string? RemotePath = null);
    public sealed record ByEmail(string Email);
    public sealed record NoAddressInIt(Guid ServerId, string RepoId, bool ShareWithTeam, int HostCount, string ToFolder);
    public sealed record Said(string Text);

    private abstract class Fake<TIn, TOut>(ServiceInfo info) : Service<TIn, TOut>
    {
        public override ServiceInfo Info => info;
        protected override ValueTask<Result<TOut>> Run(Call<TIn> c) => ValueTask.FromResult<Result<TOut>>(Error.NotFound());
    }

    [Tool] private sealed class OutRead() : Fake<Words, Said>(new(Op.Read, "a.read") { GoesOut = true });
    [Tool] private sealed class OutReadsOnly() : Fake<Words, Said>(new(Op.Execute, "a.read") { ReadsOnly = true, GoesOut = true });
    private sealed class OutReadNoTool() : Fake<Words, Said>(new(Op.Read, "a.read") { GoesOut = true });
    [Tool] private sealed class ForeignNothing() : Fake<Words, None>(new(Op.Write, "a.write") { ForeignText = true });
    [Tool] private sealed class PostWords() : Fake<Words, None>(new(Op.Write, "a.write") { GoesOut = true });
    [Tool] private sealed class KeepWords() : Fake<Words, None>(new(Op.Write, "a.write") { GoesOut = false });
    [Tool] private sealed class ReadLetter() : Fake<Words, Said>(new(Op.Read, "a.read") { ForeignText = true });
    [Tool] private sealed class SaveWords() : Fake<Words, None>(new(Op.Write, "a.write"));

    [Tool] private sealed class AddBookmark() : Fake<Addressed, None>(new(Op.Write, "a.write"));
    [Tool] private sealed class AddWatch() : Fake<Deep, None>(new(Op.Write, "a.write"));
    [Tool] private sealed class AddNote() : Fake<ToSomebody, None>(new(Op.Write, "a.write"));
    [Tool] private sealed class PublishPage() : Fake<Guid, None>(new(Op.Write, "a.write"));
    [Tool] private sealed class SendMail() : Fake<Words, None>(new(Op.Write, "a.write") { GoesOut = false });
    [Tool] private sealed class SaveSource() : Fake<Addressed, None>(new(Op.Write, "a.write") { GoesOut = false });
    [Tool] private sealed class SavePhoto() : Fake<NearMiss, None>(new(Op.Write, "a.write"));
    [Tool] private sealed class ShareBook() : Fake<Words, Said>(new(Op.Read, "a.read"));
    private sealed class SendReminder() : Fake<Addressed, None>(new(Op.Write, "a.write"));
    [Tool] private sealed class FetchPage() : Fake<Words, Said>(new(Op.Read, "a.read"));
    [Tool] private sealed class CheckFeedState() : Fake<Addressed, Said>(new(Op.Execute, "a.read") { ReadsOnly = true });
    [Tool] private sealed class OpenPage() : Fake<Words, Said>(new(Op.Read, "a.read"));
    [Tool] private sealed class LookAt() : Fake<Uri, Said>(new(Op.Read, "a.read"));
    [Tool] private sealed class ReadOpenPages() : Fake<Words, Said>(new(Op.Read, "a.read"));
    [Tool] private sealed class SearchLetters() : Fake<ByEmail, Said>(new(Op.Read, "a.read"));
    [Tool] private sealed class FetchStored() : Fake<Words, Said>(new(Op.Read, "a.read") { GoesOut = false });
    [Tool] private sealed class CheckMachine() : Fake<ByHost, None>(new(Op.Write, "a.write"));
    [Tool] private sealed class RunContainer() : Fake<ByImage, None>(new(Op.Write, "a.write"));
    [Tool] private sealed class SaveStack() : Fake<ByCompose, None>(new(Op.Write, "a.write"));
    [Tool] private sealed class AddMirror() : Fake<ByPlaces, None>(new(Op.Write, "a.write"));
    [Tool] private sealed class AddContact() : Fake<ByEmail, None>(new(Op.Write, "a.write"));
    [Tool] private sealed class MoveThing() : Fake<NoAddressInIt, None>(new(Op.Write, "a.write"));
    [Tool] private sealed class DeployThing() : Fake<Words, None>(new(Op.Write, "a.write"));

    private sealed class LookUpOutside() : Fake<Words, Said>(new(Op.Execute, "a.read") { ReadsOnly = true });
    private sealed class LookUpStored() : Fake<Words, Said>(new(Op.Read, "a.read"));
    [Tool] private sealed class PostAfterOutsideLook() : Fake<Words, None>(new(Op.Write, "a.write") { GoesOut = true, Preview = typeof(LookUpOutside) });
    [Tool] private sealed class PostAfterStoredLook() : Fake<Words, None>(new(Op.Write, "a.write") { GoesOut = true, Preview = typeof(LookUpStored) });
    [Tool] private sealed class KeepAfterOutsideLook() : Fake<Words, None>(new(Op.Write, "a.write") { Preview = typeof(LookUpOutside) });

    private static void Verify(params IService[] s) => ToolMarks.Verify(s);

    [Fact]
    public void The_start_stops_when_a_tool_that_goes_out_has_a_preview_that_could_open_the_address_before_any_yes()
    {
        Assert.Contains("runs before any yes", Assert.Throws<InvalidOperationException>(() => Verify(new PostAfterOutsideLook(), new LookUpOutside())).Message);
        Verify(new PostAfterStoredLook(), new LookUpStored());          // an Op.Read preview reads the database only
        Verify(new KeepAfterOutsideLook(), new LookUpOutside());        // and a tool that stays inside keeps its ReadsOnly preview
    }

    [Fact]
    public void The_start_stops_for_a_read_that_goes_out_and_for_foreign_text_of_an_answer_that_is_nothing()
    {
        foreach (var read in new IService[] { new OutRead(), new OutReadsOnly(), new OutReadNoTool() })
            Assert.Contains("is a read and says GoesOut", Assert.Throws<InvalidOperationException>(() => Verify(read)).Message);
        Assert.Contains("answers nothing", Assert.Throws<InvalidOperationException>(() => Verify(new ForeignNothing())).Message);
        Verify(new PostWords(), new KeepWords(), new ReadLetter(), new SaveWords());
    }

    [Fact]
    public void A_write_that_looks_like_it_goes_out_and_says_nothing_is_named_and_one_that_says_false_is_not()
    {
        IService[] all = [new PublishPage(), new AddBookmark(), new AddWatch(), new AddNote(), new SendMail(), new SaveSource(), new SavePhoto(), new ShareBook(), new SendReminder(), new PostWords(), new SaveWords()];
        // a word of the name, a url input, one in a record inside a list, a "to"; not: GoesOut said (true or false), near misses (photo, ghost, total), a read, no tool
        Assert.Equal(["add_bookmark", "add_note", "add_watch", "publish_page"], ToolMarks.UnsaidOut(all));

        var logs = new TestLogs();
        var log = logs.CreateLogger("start");
        BaseApp.WarnUnsaidOut(all, log);
        Assert.Contains("add_bookmark, add_note, add_watch, publish_page", Assert.Single(logs.Lines));
        BaseApp.WarnUnsaidOut([new SaveWords()], log);
        Assert.Single(logs.Lines);
    }

    [Fact]
    public void A_read_that_says_nothing_is_named_when_it_fetches_or_takes_an_address_and_a_write_by_any_word_of_an_input()
    {
        // reads: a verb that fetches, "open" as the verb, a url input, an input that is a Uri; not: "open" as a word, a person to search for, a read that says false
        Assert.Equal(["check_feed_state", "fetch_page", "look_at", "open_page"],
            ToolMarks.UnsaidOut([new FetchPage(), new CheckFeedState(), new OpenPage(), new LookAt(), new ReadOpenPages(), new SearchLetters(), new FetchStored(), new ShareBook()]));
        // writes: any word of an input's name, the new words of a name; not: ids, a switch, a number, "to" inside a name
        Assert.Equal(["add_contact", "add_mirror", "check_machine", "deploy_thing", "run_container", "save_stack"],
            ToolMarks.UnsaidOut([new CheckMachine(), new RunContainer(), new SaveStack(), new AddMirror(), new AddContact(), new MoveThing(), new DeployThing()]));
    }

    private sealed class ShowLetter() : Fake<Words, Said>(new(Op.Read, "a.read") { ForeignText = true });
    [Tool] private sealed class DropLetter() : Fake<Words, None>(new(Op.Write, "a.write") { Preview = typeof(ShowLetter) });

    [Fact]
    public void A_tool_whose_preview_holds_foreign_text_says_so_too()
    {
        var catalog = ToolCatalog.Build([new DropLetter(), new ShowLetter()], _ => new StringReader("drop_letter = Drops.\n"));
        Assert.True(JsonDocument.Parse(catalog.ByName["drop_letter"].ListJson).RootElement.GetProperty("_meta").GetProperty("foreignText").GetBoolean());
    }

    [Tool] private sealed class NoteWords() : Fake<Words, None>(new(Op.Write, "a.write"));

    [Fact]
    public void A_write_that_nobody_judged_says_nothing_and_so_does_a_read_that_says_false()
    {
        var catalog = ToolCatalog.Build([new NoteWords(), new FetchStored()], _ => new StringReader("note_words = Notes.\nfetch_stored = Fetches.\n"));
        foreach (var name in new[] { "note_words", "fetch_stored" })
            Assert.False(JsonDocument.Parse(catalog.ByName[name].ListJson).RootElement.TryGetProperty("_meta", out _), name);
    }

    [Fact]
    public void The_list_marks_a_tool_that_goes_out_one_that_says_it_stays_inside_and_one_whose_answer_holds_foreign_text()
    {
        var catalog = ToolCatalog.Build([new PostWords(), new ReadLetter(), new KeepWords()], _ => new StringReader("post_words = Posts.\nread_letter = Reads.\nkeep_words = Keeps.\n"));
        static JsonElement Listed(ToolEntry t) => JsonDocument.Parse(t.ListJson).RootElement;

        var post = Listed(catalog.ByName["post_words"]);
        Assert.True(post.GetProperty("_meta").GetProperty("outside").GetBoolean());
        Assert.True(post.GetProperty("annotations").GetProperty("openWorldHint").GetBoolean());
        Assert.False(post.GetProperty("_meta").TryGetProperty("foreignText", out _));

        var letter = Listed(catalog.ByName["read_letter"]);
        Assert.True(letter.GetProperty("_meta").GetProperty("foreignText").GetBoolean());
        Assert.False(letter.GetProperty("_meta").TryGetProperty("outside", out _));
        Assert.False(letter.GetProperty("annotations").GetProperty("openWorldHint").GetBoolean());

        var keep = Listed(catalog.ByName["keep_words"]);
        Assert.False(keep.GetProperty("_meta").GetProperty("outside").GetBoolean());          // somebody looked and said it stays inside
        Assert.False(keep.GetProperty("annotations").GetProperty("openWorldHint").GetBoolean());
    }

    // ---- through the door ----

    private static int _shared;

    // a routine write that goes out
    [Tool(Main = true)]
    private sealed class ShareEntry : Service<Words, Said>
    {
        public override ServiceInfo Info => new(Op.Execute, "items.write") { GoesOut = true };
        protected override ValueTask<Result<Said>> Run(Call<Words> c)
        {
            Interlocked.Increment(ref _shared);
            if (c.In.Text == "boom") throw new InvalidOperationException("the other side went away after the text left");
            return ValueTask.FromResult<Result<Said>>(new Said(c.In.Text));
        }
    }

    private const string Lines = "share_entry = Sends a text to somebody outside (a test tool).\n";

    private static void WithShareTool(Microsoft.AspNetCore.Builder.WebApplicationBuilder b) => With(b, new ShareEntry(), Lines);

    private static void With(Microsoft.AspNetCore.Builder.WebApplicationBuilder b, IService tool, string lines)
    {
        b.Services.AddSingleton(tool);
        b.Host.ConfigureContainer<IServiceCollection>((_, services) =>
        {
            // the test's own line comes from here, not from the file of the test assembly, whose lines must all be used by whoever registers any of its tools
            services.AddSingleton(sp => ToolCatalog.Build(sp.GetServices<IService>(), assembly => assembly == typeof(ToolGoesOutTests).Assembly ? new StringReader(lines)
                : assembly.GetManifestResourceStream(ToolCatalog.ResourceName) is { } file ? new StreamReader(file) : null));
            services.AddSingleton(new Base.Ui.TextCatalog(Base.Ui.Texts.Load(["de", "en"], [typeof(Base.Ui.Page).Assembly, typeof(BaseApp).Assembly, typeof(StartApp.StartAppHost).Assembly, typeof(ToolGoesOutTests).Assembly])));
        });
    }

    private static int _quiet;

    // a routine write that does not say whether it goes out
    [Tool(Main = true)]
    private sealed class QuietEntry : Service<Words, Said>
    {
        public override ServiceInfo Info => new(Op.Execute, "items.write");
        protected override ValueTask<Result<Said>> Run(Call<Words> c)
        {
            Interlocked.Increment(ref _quiet);
            return ValueTask.FromResult<Result<Said>>(new Said(c.In.Text));
        }
    }

    [Fact]
    public async Task A_write_that_does_not_say_whether_it_goes_out_is_treated_as_going_out()
    {
        _quiet = 0;
        await using var w = await World.CreateAsync(configure: b => With(b, new QuietEntry(), "quiet_entry = Keeps a text (a test tool).\n"));
        static string Code(string text) => Parse(text)["error"]!.GetValue<string>();

        // freed, and said yes to on a card of another app: neither opens it
        await w.FreeAsync(w.Mia.Id, "quiet_entry", "free");
        Assert.Equal("approval_needed", Code(World.Result(await w.CallAsync("quiet_entry", new { text = "hello" }, mode: "freed")).Text));
        Assert.Equal("approval_needed", Code(World.Result(await w.CallAsync("quiet_entry", new { text = "hello" }, mode: "approved", tamper: c => c["via"] = "card")).Text));
        Assert.Equal(0, _quiet);

        Assert.False(World.Result(await w.CallAsync("quiet_entry", new { text = "hello" }, mode: "approved")).IsError);
        Assert.Equal(1, _quiet);

        // the list says it may reach outside; "nobody said" stays visible as a missing statement
        var list = await w.SendAsync(Rpc("tools/list"), w.Hub.Statement("sub-mia", "tools/list"));
        var listed = list.Result.GetProperty("tools").EnumerateArray().Single(t => t.GetProperty("name").GetString() == "quiet_entry");
        Assert.True(listed.GetProperty("annotations").GetProperty("openWorldHint").GetBoolean());
        Assert.False(listed.TryGetProperty("_meta", out var meta) && meta.TryGetProperty("outside", out _));
    }

    private static async Task<Result<TOut>> RunAsync<TIn, TOut>(StartAppKit kit, TestPerson who, Service<TIn, TOut> service, TIn input)
    {
        await using var scope = kit.App.Services.CreateAsyncScope();
        var request = scope.ServiceProvider.GetRequiredService<RequestScope>();
        Assert.NotNull(await request.ResolveCallerAsync(who.Token, TestContext.Current.CancellationToken));
        if (service.Info.StepUp is { } purpose) request.ConfirmByButton(purpose);
        return await request.Run(service, input, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Through_the_door_a_routine_tool_that_goes_out_asks_in_a_chat_and_when_freed_before_it_got_the_mark_and_runs_on_the_approval_alone()
    {
        _shared = 0;
        await using var w = await World.CreateAsync(configure: WithShareTool);
        static string Code(string text) => Parse(text)["error"]!.GetValue<string>();
        static Action<Dictionary<string, object>> Chat() => c => { c["chat"] = "chat_01-A"; c["app"] = "startapp"; c["cex"] = (long)c["iat"] + 3600; };

        // the chat's yes covers a routine write, not this one
        Assert.False(World.Result(await w.CallAsync("create_item", new { title = "Buy tea", note = "" }, mode: "chat", tamper: Chat())).IsError);
        var chat = World.Result(await w.CallAsync("share_entry", new { text = "hello" }, mode: "chat", tamper: Chat()));
        Assert.True(chat.IsError);
        Assert.Equal("approval_needed", Code(chat.Text));
        Assert.Equal(0, _shared);

        // freed before the tool got the mark: the row is still there and opens nothing, not for the hub and not for a token
        await w.FreeAsync(w.Mia.Id, "share_entry", "free");
        Assert.Equal("approval_needed", Code(World.Result(await w.CallAsync("share_entry", new { text = "hello" }, mode: "freed")).Text));
        var (token, _) = await TokenAsync(w.Db, w.Mia.Id);
        var (_, refused, texts) = await CallAsync(w.Kit, token, "share_entry", new { text = "hello" });
        Assert.True(refused);
        Assert.Equal("approval_needed", Code(texts[0]));
        // a card's yes is not enough either
        Assert.Equal("approval_needed", Code(World.Result(await w.CallAsync("share_entry", new { text = "hello" }, mode: "approved", tamper: c => c["via"] = "card")).Text));
        Assert.Equal(0, _shared);

        // the person can neither free it nor do they see a choice: the page "AI tools" says it always asks, also with an old row
        var nora = await w.Kit.AddPersonAsync("nora", "member", "en");
        await w.FreeAsync(nora.Id, "share_entry", "free");
        var row = (await RunAsync(w.Kit, nora, w.Kit.App.Services.GetRequiredService<ReadFreedTools>(), default(None))).Value.Tools.Single(t => t.Name == "share_entry");
        Assert.False(row.CanBeFreed);
        Assert.Equal(AiToolState.Ask, row.State);
        var free = await RunAsync(w.Kit, nora, w.Kit.App.Services.GetRequiredService<FreeTool>(), new FreeToolInput("share_entry", "free"));
        Assert.Equal("tool.not_freeable", free.Error!.Code);
        var page = await (await w.Kit.Client.SendAsync(w.Kit.Get("/settings/ai-tools", nora.Token), TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Share a text", page);
        Assert.DoesNotContain("/settings/ai-tools/share_entry", page);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await w.Kit.Client.SendAsync(w.Kit.Get("/settings/ai-tools/share_entry", nora.Token), TestContext.Current.CancellationToken)).StatusCode);

        // the approval of exactly these values runs it, once
        var approved = World.Result(await w.CallAsync("share_entry", new { text = "hello" }, mode: "approved"));
        Assert.False(approved.IsError);
        Assert.Equal(1, _shared);

        // a restart empties the memory of used statements: the approved call still never runs again, also when the first run failed half way
        foreach (var (text, runs) in new[] { ("once", 2), ("boom", 3) })
        {
            var statement = w.Hub.Statement("sub-mia", "share_entry", JsonSerializer.Serialize(new { text }), "approved");
            var body = Rpc("tools/call", new { name = "share_entry", arguments = new { text } });
            Assert.Equal(text == "boom", World.Result(await w.SendAsync(body, statement)).IsError);
            w.Kit.App.Services.GetRequiredService<StatementReplays>().Forget();
            var again = await w.SendAsync(body, statement);
            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, again.Status);
            Assert.Equal("replay", again.Error.GetProperty("data").GetProperty("reason").GetString());
            Assert.Equal(runs, _shared);
        }

        // and the list the hub reads says so
        var list = await w.SendAsync(Rpc("tools/list"), w.Hub.Statement("sub-mia", "tools/list"));
        var listed = list.Result.GetProperty("tools").EnumerateArray().Single(t => t.GetProperty("name").GetString() == "share_entry");
        Assert.True(listed.GetProperty("_meta").GetProperty("outside").GetBoolean());
        Assert.True(listed.GetProperty("annotations").GetProperty("openWorldHint").GetBoolean());
    }
}
