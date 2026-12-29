using System.Buffers;
using System.Text;
using System.Text.Json;
using Base.Service;
using Base.Ui;

namespace Base.Tests;

/// <summary>The chat part without a browser (decision 1143): what a model says is never markup, a stream taken up again has no word missing or twice, and nobody finds another's answer.</summary>
public class ChatTests
{
    private static readonly TextSet Texts = new TextCatalog(Base.Ui.Texts.Load(["de", "en"], typeof(Base.Ui.Page).Assembly)).For("en", null);

    private static string Markup(IComponent part)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Texts);
        part.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Theory]
    [InlineData("<script>alert(1)</script>", "<script")]
    [InlineData("<img src=x onerror=alert(1)>", "<img")]
    [InlineData("[x](javascript:alert(1))", "href")]
    [InlineData("[x](http://example.com)", "href")]
    [InlineData("see http://example.com/a", "href")]
    [InlineData("[x](https://" + "name@example.com)", "href")]
    [InlineData("| <b>a</b> |\n|---|\n| <i>b</i> |", "<b>")]
    [InlineData("```\n</code></pre><script>\n```", "<script")]
    public void What_a_model_says_is_never_markup_and_only_https_is_a_link(string said, string never) => Assert.DoesNotContain(never, Markup(new ChatText(said)));

    [Fact]
    public void Lists_keep_their_levels_and_their_numbers_and_https_links_open_apart()
    {
        var html = Markup(new ChatText("1. one\n   - inner\n     deeper words\n\n2. two\n\nText [here](https://example.com/x)."));
        Assert.Contains("<ol><li>one<ul><li>inner<br>deeper words</li></ul></li><li>two</li></ol>", html);
        Assert.Contains("href=\"https://example.com/x\" target=\"_blank\" rel=\"noopener noreferrer\"", html);
    }

    [Theory]
    [InlineData("Some **bold", "Some <strong>bold</strong>")]
    [InlineData("Run `ls", "Run <code>ls</code>")]
    [InlineData("See [the manual](https://example.com/pa", "See the manual")]
    [InlineData("Words\n\n| Month | Sum |", "<p>Words</p>")]
    [InlineData("Words\n\n-", "<p>Words</p>")]
    public async Task While_it_runs_no_raw_marks_are_shown(string said, string shown)
    {
        using var run = new ChatRun("question-1", Texts);
        run.Write(said);
        var seen = await ReadAsync(run, 0, until: 1);
        Assert.Contains(shown, seen.Html);
        Assert.DoesNotContain("**", seen.Html);
        Assert.DoesNotContain("|", seen.Html);
    }

    // a reader as the script is one: applies {keep, html} to its list of elements and remembers the number
    private sealed class Reader
    {
        public readonly List<string> Blocks = [];
        public long Number;
        public string State = "running";
        public string Html => string.Concat(Blocks);

        public void Take(SseEvent e)
        {
            using var d = JsonDocument.Parse(e.Data);
            var root = d.RootElement;
            if (!root.TryGetProperty("keep", out var keep)) return;
            Number = root.GetProperty("n").GetInt64();
            State = root.GetProperty("state").GetString()!;
            Blocks.RemoveRange(keep.GetInt32(), Blocks.Count - keep.GetInt32());
            if (root.GetProperty("html").GetString() is { Length: > 0 } html) Blocks.Add(html);          // (all new elements as one piece: enough to compare the text)
        }
    }

    private static async Task<Reader> ReadAsync(ChatRun run, long after, int until = int.MaxValue, Reader? into = null)
    {
        var reader = into ?? new Reader();
        var n = 0;
        await foreach (var e in run.Follow(after, TestContext.Current.CancellationToken))
        {
            reader.Take(e);
            if (e.Name != "start" && ++n >= until) break;
        }
        return reader;
    }

    [Fact]
    public async Task A_stream_taken_up_again_from_any_number_ends_as_the_whole_answer_does()
    {
        using var run = new ChatRun("question-1", Texts);
        var whole = ReadAsync(run, 0);
        var words = "One two three.\n\nFour **five** six.\n\n| a | b |\n|---|---|\n| 1 | 2 |\n\nSeven.";
        var cut = new List<(long Number, string Html)>();
        foreach (var piece in words.Chunk(3))
        {
            run.Write(new string(piece));
            var snapshot = await ReadAsync(run, 0, until: 1);
            cut.Add((snapshot.Number, snapshot.Html));
        }
        run.Step("t", "Looks it up");
        run.Step("t", "Looked it up", ChatStepState.Done);
        run.Done();
        var end = (await whole).Html;
        Assert.Contains("Seven.", end);
        Assert.Equal(1, end.Split("Looked it up").Length - 1);
        Assert.DoesNotContain("Looks it up", end);
        foreach (var (number, html) in cut)
        {
            // a reader had the page as it was then, and follows from that number
            var taken = new List<SseEvent>();
            await foreach (var e in run.Follow(number, TestContext.Current.CancellationToken)) taken.Add(e);
            using var d = JsonDocument.Parse(Assert.Single(taken).Data);
            var keep = d.RootElement.GetProperty("keep").GetInt32();
            var again = d.RootElement.GetProperty("html").GetString()!;
            // the kept elements are exactly the start of the whole answer, and what follows is exactly the rest
            var tags = Elements(end);
            Assert.Equal(string.Concat(tags.Skip(keep)), again);
            Assert.StartsWith(string.Concat(tags.Take(keep)), html);
        }
    }

    // the top-level elements of an answer's markup
    private static List<string> Elements(string html)
    {
        var all = new List<string>();
        var depth = 0;
        var from = 0;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(html, "<(/?)([a-z0-9]+)[^>]*?(/?)>"))
        {
            var isVoid = m.Groups[2].Value is "br" or "input" or "img" || m.Groups[3].Value == "/";
            if (m.Groups[1].Value == "/") depth--; else if (!isVoid) depth++;
            if (depth == 0 && !(m.Groups[1].Value != "/" && !isVoid)) { all.Add(html[from..(m.Index + m.Length)]); from = m.Index + m.Length; }
        }
        return all;
    }

    [Fact]
    public async Task Stop_keeps_the_words_says_it_once_and_takes_no_more()
    {
        using var run = new ChatRun("question-1", Texts);
        run.Write("Half an ans");
        run.Stop();
        run.Write("wer that comes too late");
        run.Done();
        Assert.True(run.Stopped.IsCancellationRequested);
        Assert.Equal(ChatState.Stopped, run.State);
        Assert.Equal("Half an ans", run.Markdown);
        var seen = await ReadAsync(run, 0);
        Assert.Equal("stopped", seen.State);
        Assert.Equal(1, seen.Html.Split("chat-stopped").Length - 1);
    }

    [Fact]
    public void Only_the_person_who_asked_finds_the_answer_and_a_chat_has_one_at_a_time()
    {
        var runs = new Base.Web.ChatRuns(new TextCatalog(Base.Ui.Texts.Load(["de", "en"], typeof(Base.Ui.Page).Assembly)), new Assets([typeof(Base.Ui.Page).Assembly], new Dictionary<string, byte[]>()), TimeProvider.System);
        Caller Person(Guid id) => new(id, "member", "Test Person", "en", "auto", null, Guid.NewGuid(), "t", false);
        var (mine, other) = (Person(Guid.NewGuid()), Person(Guid.NewGuid()));
        var run = runs.Start(mine, "chat-1", "question-1");
        Assert.NotNull(run);
        Assert.Null(runs.Start(mine, "chat-1", "question-2"));
        Assert.Same(run, runs.Find(mine, "chat-1"));
        Assert.Null(runs.Find(mine, "chat-1", "question-2"));
        Assert.Null(runs.Find(other, "chat-1"));
        run!.Done();
        Assert.NotNull(runs.Start(mine, "chat-1", "question-2"));
    }

    [Theory]
    [InlineData("", "", false)]
    [InlineData("   \n ", "", false)]
    [InlineData("hello", "", true)]
    [InlineData("", "question-1", true)]
    public void Only_words_or_a_question_to_answer_again_are_sent(string text, string retry, bool sent)
    {
        var form = new Base.Ui.FormData(new Microsoft.AspNetCore.Http.FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["text"] = text, ["retry"] = retry }));
        Assert.Equal(sent, ChatAsk.From(form) is not null);
    }
}
