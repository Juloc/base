using System.Globalization;
using System.Text.Json.Nodes;

namespace Base.Tests;

/// <summary>
/// The chat part in a real browser (decision 1143), against the made-up stream of the catalogue: what a person does with it while an answer comes. CHAT_PICTURES names a folder for pictures.
/// </summary>
public partial class SoftNavBrowserTests
{
    private const string ChatAt = "/base/catalog/chat";
    private const string Running = "!!document.querySelector('.chat-msg.ai.running')";
    private const string Ended = "!document.querySelector('.chat-msg.ai.running') && !!document.querySelector('.chat-msg.ai .chat-under')";
    private const string LastBody = "[...document.querySelectorAll('.chat-msg.ai .chat-body')].at(-1)";
    // the words of the last answer without the time, the keys and their hidden copy of the source
    private const string Said = "(() => { const b = " + LastBody + ".cloneNode(true); b.querySelectorAll('.chat-under, button').forEach(x => x.remove()); return b.textContent; })()";

    private sealed partial class Page
    {
        public Task WheelAsync(int x, int y, int by) => SendAsync("Input.dispatchMouseEvent", new JsonObject { ["type"] = "mouseWheel", ["x"] = x, ["y"] = y, ["deltaX"] = 0, ["deltaY"] = by });

        public Task ScriptsOffAsync() => SendAsync("Emulation.setScriptExecutionDisabled", new JsonObject { ["value"] = true });

        public async Task<int> NumberAsync(string expression) => int.Parse(await TextAsync($"String(Math.round({expression}))"), CultureInfo.InvariantCulture);

        public async Task AskAsync(string scenario, string words = "What did the heating cost?")
        {
            await UntilAsync("!!customElements.get('b-chat')");
            await RunAsync($"document.querySelector('input[name=scenario][value={scenario}]').checked = true; document.querySelector('.chat-input').value = '{words}'; document.querySelector('.chat-send').click()");
        }

        public async Task ShotAsync(string name)
        {
            if (Environment.GetEnvironmentVariable("CHAT_PICTURES") is { Length: > 0 } folder) await PictureAsync(Path.Combine(folder, name + ".png"));
        }
    }

    // a measured value, for the output of the test and, with CHAT_PICTURES, a file beside the pictures
    private static void Measured(string line)
    {
        TestContext.Current.TestOutputHelper!.WriteLine(line);
        if (Environment.GetEnvironmentVariable("CHAT_PICTURES") is { Length: > 0 } folder) File.AppendAllText(Path.Combine(folder, "measured.txt"), line + "\n");
    }

    private static async Task<Page> ChatAsync(int width, int height, bool bar = false)
    {
        var page = await Page.OpenAsync(role: "admin", bar: bar);
        await page.WidthAsync(width, height);
        await page.LoadAsync(ChatAt + "?new=1", width);
        await page.UntilAsync("!!customElements.get('b-chat')");
        return page;
    }

    [Fact]
    public async Task The_composer_is_one_row_when_empty_and_grows_to_five_lines_and_no_spaces_are_sent()
    {
        await using var page = await ChatAsync(390, 844);
        const string Height = "document.querySelector('.chat-composer').getBoundingClientRect().height";
        var empty = await page.NumberAsync(Height);
        Assert.InRange(empty, 44, 64);
        await page.RunAsync("{ const t = document.querySelector('.chat-input'); t.value = 'A long question. '.repeat(60); t.dispatchEvent(new Event('input', { bubbles: true })); }");
        var full = await page.NumberAsync(Height);
        Assert.InRange(full, 120, 160);
        Assert.True(await page.IsAsync("(() => { const t = document.querySelector('.chat-input'); return t.scrollHeight > t.clientHeight; })()"));
        await page.ShotAsync("composer-long-390");
        await page.RunAsync("document.querySelector('.chat-input').value = '   \\n  '; document.querySelector('.chat-send').click()");
        Assert.True(await page.IsAsync("!document.querySelector('.chat-msg') && !document.querySelector('.chat-line:not([hidden])')"));
        Measured($"composer: empty {empty} px, long {full} px");
        page.AssertNoScriptError();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Scrolled_up_while_an_answer_comes_stays_put_also_at_its_end(bool touch)
    {
        await using var page = await ChatAsync(390, 560);
        if (touch) await page.TouchAsync();
        await page.AskAsync("long");
        await page.UntilAsync("document.documentElement.scrollHeight > innerHeight + 250 && scrollY > 200");
        if (touch) await page.SwipeAsync(195, 150, 0, 260, slow: true);
        else await page.WheelAsync(195, 200, -300);
        await Task.Delay(600, TestContext.Current.CancellationToken);
        var at = await page.NumberAsync("scrollY");
        Assert.True(await page.IsAsync(Running), "the answer still comes");
        Assert.True(await page.IsAsync("document.documentElement.scrollHeight - scrollY - innerHeight > 40"), "we are above the bottom");
        await page.UntilAsync("document.querySelector('.chat-latest.fresh:not([hidden])')");
        await page.ShotAsync("scrolled-up-390" + (touch ? "-touch" : ""));
        await page.UntilAsync(Ended);
        await Task.Delay(400, TestContext.Current.CancellationToken);
        var moved = Math.Abs(await page.NumberAsync("scrollY") - at);
        Measured($"moved while scrolled up: {moved} px");
        Assert.Equal(0, moved);
        await page.ClickAsync(".chat-latest");
        await page.UntilAsync("document.documentElement.scrollHeight - scrollY - innerHeight <= 2 && document.querySelector('.chat-latest').hidden");
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task At_the_bottom_the_page_follows_and_the_end_does_not_jump_and_takes_no_focus()
    {
        await using var page = await ChatAsync(390, 700);
        await page.RunAsync("new MutationObserver((m, o) => { if (document.querySelector('.chat-wait')) { window.__alive = window.__sent === undefined ? 0 : performance.now() - window.__sent; o.disconnect(); } }).observe(document.querySelector('.chat-thread'), { childList: true, subtree: true })");
        await page.RunAsync("document.addEventListener('submit', () => { window.__sent = performance.now(); }, true)");
        await page.AskAsync("long");
        var alive = await page.NumberAsync("window.__alive");
        Assert.InRange(alive, 0, 100);
        await page.ShotAsync("waiting-390");
        await page.RunAsync("document.activeElement.blur()");
        // the place of the first words is recorded at every frame: at the end it must not move by more than the line that was written
        await page.RunAsync("""
            window.__jumps = []; { let last = null; const step = () => { const b = document.querySelector('.chat-msg.ai.running .chat-body'); const under = document.querySelector('.chat-msg.ai .chat-under');
              const d = document.documentElement; window.__jumps.push(d.scrollHeight - scrollY - innerHeight); if (!under) requestAnimationFrame(step); }; requestAnimationFrame(step); }
            """);
        await page.UntilAsync(Ended);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        var worst = await page.NumberAsync("Math.max(...window.__jumps)");
        Measured($"first sign of life {alive} ms, furthest from the bottom while following {worst} px");
        Assert.InRange(worst, 0, 2);
        Assert.False(await page.IsAsync("document.activeElement === document.querySelector('.chat-input')"));
        await page.ShotAsync("long-end-390");
        await page.RunAsync("scrollTo(0, 0)");
        await page.ShotAsync("long-top-390");
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task A_table_on_a_phone_scrolls_in_itself_and_keeps_its_words_whole()
    {
        await using var page = await ChatAsync(390, 844);
        await page.AskAsync("long");
        await page.UntilAsync(Ended);
        Assert.True(await page.IsAsync("document.documentElement.scrollWidth <= innerWidth"), "the page is not wider than the window");
        Assert.True(await page.IsAsync("document.querySelector('.md-table').scrollWidth > document.querySelector('.md-table').clientWidth"));
        // every word of every cell stands in one piece on one line
        Assert.Equal("", await page.TextAsync("""
            (() => { const broken = []; for (const cell of document.querySelectorAll('.md-table th, .md-table td')) { const walk = document.createTreeWalker(cell, NodeFilter.SHOW_TEXT);
              for (let n; (n = walk.nextNode());) for (const m of n.textContent.matchAll(/\S+/g)) { const r = document.createRange(); r.setStart(n, m.index); r.setEnd(n, m.index + m[0].length); if (r.getClientRects().length > 1) broken.push(m[0]); } } return broken.join(' '); })()
            """));
        Assert.True(await page.IsAsync("(() => { const p = document.querySelector('.md-code pre'); return p.scrollWidth > p.clientWidth && getComputedStyle(p).whiteSpace === 'pre'; })()"));
        Assert.True(await page.IsAsync("document.querySelectorAll('.chat-body li > ul li').length === 2"), "the inner list keeps its level");
        await page.RunAsync("document.querySelector('.md-table').scrollIntoView({ block: 'center' })");
        await page.ShotAsync("table-390");
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task Stop_keeps_the_words_says_it_once_and_the_next_question_could_be_written()
    {
        await using var page = await ChatAsync(1440, 900);
        await page.AskAsync("long");
        await page.UntilAsync(LastBody + ".textContent.length > 120");
        await page.RunAsync("document.querySelector('.chat-input').value = 'my next question'");
        await page.ShotAsync("streaming-1440");
        await page.ClickAsync(".chat-send");
        await page.UntilAsync("!document.querySelector('.chat-msg.ai.running') && !!document.querySelector('.chat-stopped')");
        var kept = await page.TextAsync(Said);
        Assert.True(kept.Length > 120);
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.Equal(kept, await page.TextAsync(Said));
        Assert.Equal("1", await page.TextAsync("String(document.querySelectorAll('.chat-stopped').length)"));
        Assert.Equal("my next question", await page.TextAsync("document.querySelector('.chat-input').value"));
        await page.LoadAsync(ChatAt, 1440);
        Assert.Equal("1", await page.TextAsync("String(document.querySelectorAll('.chat-stopped').length)"));
        Assert.Equal(kept, await page.TextAsync(Said));
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task A_lost_connection_is_taken_up_again_with_no_word_missing_or_twice()
    {
        await using var page = await ChatAsync(390, 844);
        await page.AskAsync("lost");
        await page.UntilAsync("!!document.querySelector('.chat-line:not([hidden])')");
        await page.ShotAsync("lost-390");
        await page.UntilAsync(Ended);
        var live = await page.TextAsync(Said);
        Assert.Contains("one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty.", live);
        Assert.Contains("That is the end of the answer.", live);
        Assert.True(await page.IsAsync("document.querySelector('.chat-line').hidden && document.querySelectorAll('.chat-msg.ai').length === 1"));
        await page.LoadAsync(ChatAt, 390);
        Assert.Equal(live, await page.TextAsync(Said));
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task A_page_loaded_again_in_the_middle_shows_what_is_there_and_goes_on()
    {
        await using var page = await ChatAsync(390, 844);
        await page.AskAsync("long");
        await page.UntilAsync(LastBody + ".textContent.length > 100");
        await page.LoadAsync(ChatAt, 390);
        Assert.True(await page.IsAsync(Running), "still running");
        Assert.True(await page.IsAsync(LastBody + ".textContent.length > 80"), "what was there is there");
        await page.UntilAsync(Ended);
        var live = await page.TextAsync(Said);
        Assert.Contains("That is all.", live);
        await page.LoadAsync(ChatAt, 390);
        Assert.Equal(live, await page.TextAsync(Said));
        Assert.Equal("1", await page.TextAsync("String(document.querySelectorAll('.chat-msg.me').length)"));
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task Again_after_a_failure_does_not_store_the_question_twice_and_the_blocks_look_like_rows()
    {
        await using var page = await ChatAsync(390, 844);
        await page.AskAsync("fail");
        await page.UntilAsync("!!document.querySelector('.chat-failed')");
        Assert.Contains("First I take the made-up figures", await page.TextAsync(Said));
        await page.ShotAsync("failed-390");
        await page.ClickAsync(".chat-retry");
        await page.UntilAsync("!!document.querySelector('.chat-msg.ai .chat-failed') && !document.querySelector('.chat-msg.ai.running')");
        await page.LoadAsync(ChatAt, 390);
        Assert.Equal("1,1", await page.TextAsync("document.querySelectorAll('.chat-msg.me').length + ',' + document.querySelectorAll('.chat-msg.ai').length"));
        await page.LoadAsync(ChatAt + "?new=1", 390);
        foreach (var (width, height) in new[] { (390, 844), (1440, 900) })
        {
            await page.WidthAsync(width, height);
            await page.LoadAsync(ChatAt + "?new=1", width);
            await page.AskAsync("blocks", "Why did I pay more?");
            await page.UntilAsync(Ended);
            await page.ShotAsync("blocks-" + width);
            await page.RunAsync("document.documentElement.setAttribute('data-scheme', 'dark')");
            await Task.Delay(500, TestContext.Current.CancellationToken);
            await page.ShotAsync("blocks-dark-" + width);
            Assert.True(await page.IsAsync("document.documentElement.scrollWidth <= innerWidth"));
            Assert.True(await page.IsAsync("document.querySelector('.chat-chart .ch-plot').getBoundingClientRect().height <= 140"));
            Assert.Equal("3", await page.TextAsync("String(document.querySelector('.chat-rows > ul').children.length)"));
        }
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task The_one_menu_key_opens_the_choices_inside_the_window_and_names_the_chosen_one_on_a_wide_window()
    {
        await using var page = await ChatAsync(390, 844);
        foreach (var width in new[] { 390, 900, 1440 })
        {
            await page.WidthAsync(width, width == 390 ? 844 : 900);
            await page.LoadAsync(ChatAt + "?new=1", width);
            await page.UntilAsync("!!customElements.get('b-chat')");
            await page.ClickAsync(".chat-key");
            await page.UntilAsync("document.querySelector('.chat-choices details').open");
            Assert.True(await page.IsAsync("(() => { const r = document.querySelector('.chat-panel').getBoundingClientRect(); return r.width > 200 && r.left >= 0 && r.right <= innerWidth && r.top >= 0 && r.bottom <= innerHeight; })()"), await page.TextAsync("JSON.stringify(document.querySelector('.chat-panel').getBoundingClientRect())"));
            await Task.Delay(600, TestContext.Current.CancellationToken);
            await page.ShotAsync("choices-" + width);
            await page.ClickAsync("input[name=scenario][value=long]");
            Assert.Equal(width >= 700 ? "Long" : "none", await page.TextAsync("getComputedStyle(document.querySelector('.chat-named')).display === 'none' ? 'none' : document.querySelector('.chat-named').textContent"));
        }
        await page.WidthAsync(390, 844);
        await page.LoadAsync(ChatAt + "?list=1", 390);
        await page.ShotAsync("list-390");
        await page.RunAsync("document.documentElement.setAttribute('data-scheme', 'dark')");
        await Task.Delay(500, TestContext.Current.CancellationToken);
        await page.ShotAsync("list-dark-390");
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task The_field_stands_above_the_bar_of_the_app()
    {
        await using var page = await ChatAsync(390, 844, bar: true);
        await page.UntilAsync("document.querySelector('.chat-composer').getBoundingClientRect().bottom <= Math.min(...[...document.querySelectorAll('.pill, .frame-bar:not([hidden])')].map(b => b.getBoundingClientRect().top))");          // settled: the bar is measured by script after the first paint
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task A_bar_that_grows_after_the_chat_was_measured_lifts_the_field()
    {
        await using var page = await ChatAsync(390, 844, bar: true);
        const string Above = "document.querySelector('.chat-composer').getBoundingClientRect().bottom <= Math.min(...[...document.querySelectorAll('.pill, .frame-bar:not([hidden])')].map(b => b.getBoundingClientRect().top))";
        await page.UntilAsync(Above);
        await page.RunAsync("document.querySelector('.frame-bar:not([hidden])').style.height = '180px'");        // nothing else of the page changes its size: only the bar tells
        await page.UntilAsync("document.querySelector('.frame-bar:not([hidden])').offsetHeight >= 180");
        await page.UntilAsync(Above);
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task With_the_keyboard_up_the_field_stays_on_the_screen()
    {
        await using var page = await ChatAsync(390, 400);
        await page.AskAsync("plain");
        await page.UntilAsync(Ended);
        await page.RunAsync("document.querySelector('.chat-input').focus()");
        await Task.Delay(300, TestContext.Current.CancellationToken);
        // on the screen, and right above whatever lies at its bottom
        const string Limit = "Math.min(innerHeight, ...[...document.querySelectorAll('.pill, .actions-dock, .frame-bar:not([hidden])')].map(b => b.getBoundingClientRect()).filter(r => r.height > 0).map(r => r.top))";
        Assert.True(await page.IsAsync($"(() => {{ const r = document.querySelector('.chat-composer').getBoundingClientRect(); return r.top >= 0 && r.bottom <= {Limit} && r.bottom > {Limit} - 24; }})()"), await page.TextAsync("JSON.stringify(document.querySelector('.chat-composer').getBoundingClientRect()) + ' limit ' + " + Limit));
        await page.ShotAsync("keyboard-390x400");
        page.AssertNoScriptError();
    }

    [Fact]
    public async Task Without_script_the_form_asks_and_the_page_comes_back_with_the_answer()
    {
        await using var page = await ChatAsync(390, 844);
        await page.ScriptsOffAsync();
        await page.LoadAsync(ChatAt + "?new=1", 390);
        Assert.False(await page.IsAsync("!!customElements.get('b-chat')"), "no script ran");
        await page.RunAsync("window.__left = 1; document.querySelector('.chat-input').value = 'Without script?'; document.querySelector('.chat-send').click()");
        await page.UntilAsync("window.__left !== 1 && document.readyState === 'complete' && !!document.querySelector('.chat-msg.ai .chat-under')");
        Assert.Contains("made-up answer", await page.TextAsync(Said));
        Assert.Equal("Without script?", await page.TextAsync("document.querySelector('.chat-msg.me .chat-bubble').textContent"));
        await page.ShotAsync("noscript-390");
    }
}
