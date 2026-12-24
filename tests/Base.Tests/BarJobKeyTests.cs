using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>A job key as an action of a page's bar (decision 1027): every place it is written has an id of its own and names its job, at most one key is filled, it goes into the "⋮" as itself, and a bar without one is as before.</summary>
public partial class BarJobKeyTests
{
    private static readonly TextSet Texts = HtmlWriterTests.Texts([("t.a", "Alpha"), ("t.b", "Beta"), ("bar.more", "More"), ("bar.actions", "Actions"), ("jobkey.lost", "Lost"), ("jobkey.waiting", "Waiting"),
        ("jobkey.starting", "Starting"), ("jobkey.running", "Running"), ("jobkey.percent", "{n} %"), ("jobkey.of", "{n} of {total}"), ("jobkey.done", "Done"), ("jobkey.back", "Back"), ("jobkey.retry", "Try again"),
        ("jobkey.again", "Again"), ("jobkey.open", "Open")]);

    [GeneratedRegex("<b-jobkey class=\"([^\"]*)\" id=\"([^\"]*)\" data-job=\"([^\"]*)\" data-state=\"([a-z]+)\".*?</b-jobkey>", RegexOptions.Singleline)]
    private static partial Regex Keys();

    private static JobKey Key(string id, ButtonKind kind, JobKeyState? state = null) => new("/go", id == "a" ? "t.a" : "t.b") { Id = id, Kind = kind, State = state ?? JobKeyState.Ready };

    private static bool Filled(string key) => key.Contains("class=\"btn go jk-key", StringComparison.Ordinal);

    // every place a frame writes: the top bar with its popover, the dock, and the two kinds of lines of a phone's "⋮"
    private static string Everywhere(params IComponent[] actions)
    {
        var p = PageActions.Of([new ActionBar(null, null, actions) { Pill = true }])!;
        var fit = new BarFit(2, "A page", false);
        p.Plan(fit, 0);
        return HtmlWriterTests.Render((ref Html h) =>
        {
            p.WriteButtons(ref h, "m", "top-acts", round: true, fit: fit);
            p.WriteButtons(ref h, "d", "dock-acts", dock: true);
            p.WriteMovedFirst(ref h);
            p.WriteRest(ref h);
        }, Texts);
    }

    [Theory]
    [InlineData("ready")]
    [InlineData("running")]
    [InlineData("failed")]
    public void Every_place_writes_the_key_as_a_copy_with_an_id_of_its_own(string name)
    {
        var state = name == "running" ? JobKeyState.Running(10) : name == "failed" ? JobKeyState.Failed("t.a") : JobKeyState.Ready;
        var html = Everywhere(Key("a", ButtonKind.Primary, state), Key("b", ButtonKind.Quiet, state));
        var keys = Keys().Matches(html);
        var ids = keys.Select(m => m.Groups[2].Value).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        foreach (var place in new[] { "a-top-acts", "b-top-acts", "a-dock-acts", "b-dock-acts", "a-moved", "b-lines" }) Assert.Contains(place, ids);
        Assert.All(keys, m => Assert.Equal((name, m.Groups[2].Value[..1]), (m.Groups[4].Value, m.Groups[3].Value)));
        // the sentence of each copy has an id of its own too
        var says = Regex.Matches(html, "class=\"jk-say\" id=\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(says.Count, says.Distinct().Count());
    }

    [Fact]
    public void Only_the_main_key_is_filled()
    {
        var keys = Keys().Matches(Everywhere(Key("a", ButtonKind.Primary), Key("b", ButtonKind.Primary))).ToList();
        Assert.All(keys.Where(m => m.Groups[3].Value == "a"), m => Assert.True(Filled(m.Value), m.Groups[2].Value));
        Assert.All(keys.Where(m => m.Groups[3].Value == "b"), m => { Assert.False(Filled(m.Value), m.Groups[2].Value); Assert.Contains("class=\"btn jk-key", m.Value); });
        Assert.All(keys.Where(m => m.Groups[3].Value == "a" && m.Groups[2].Value == "a-top-acts"), m => Assert.Contains("top-main", m.Groups[1].Value));
    }

    [Fact]
    public void In_the_menu_it_is_the_key_itself_and_shows_its_state()
    {
        var keys = Keys().Matches(Everywhere(Key("a", ButtonKind.Primary), Key("b", ButtonKind.Quiet, JobKeyState.Running(40)))).ToList();
        var moved = keys.Single(m => m.Groups[2].Value == "a-moved");
        Assert.Contains("fit-twin", moved.Groups[1].Value);
        var line = keys.Single(m => m.Groups[2].Value == "b-lines");
        Assert.Equal("running", line.Groups[4].Value);
        Assert.Contains("40 %", line.Value);
    }

    [Fact]
    public void In_place_it_keeps_its_id_and_a_key_without_one_is_refused()
    {
        var html = HtmlWriterTests.Render((ref Html h) => new ActionBar(null, null, Key("b", ButtonKind.Quiet)).Write(ref h), Texts);
        Assert.Contains("id=\"b\"", html);
        Assert.Contains("data-job=\"b\"", html);      // an answer's plain key keeps the classes of the bar only for a key that names its job
        Assert.Contains("class=\"btn jk-key", html);      // tonal
        Assert.Throws<InvalidOperationException>(() => HtmlWriterTests.Render((ref Html h) => new ActionBar(null, null, new JobKey("/go", "t.a")).Write(ref h), Texts));
    }

    [Fact]
    public void A_bar_without_a_job_key_has_nothing_of_it()
    {
        var html = Everywhere(new LinkButton("/a", "t.a", ButtonKind.Primary) { IconName = "check" }, new LinkButton("/b", "t.b", ButtonKind.Quiet) { IconName = "check" });
        Assert.DoesNotContain("jk", html);
        Assert.DoesNotContain("data-job", html);
    }

    [Fact]
    public void The_script_keeps_every_copy_in_step_and_the_stylesheet_places_the_bar_keys()
    {
        var script = Repo.Read("src", "Base.Ui", "Components", "JobKey", "JobKey.js");
        Assert.Contains("b-jobkey[data-job]", script);
        Assert.Contains("asCopy(fresh, this)", script);
        Assert.Contains("b-jobkey.jk-bar:not(.top-main)", Repo.Read("src", "Base.Ui", "Components", "ActionPill", "ActionPill.js"));
        var css = Repo.Read("src", "Base.Ui", "Components", "JobKey", "JobKey.css");
        Assert.Contains(".dock-acts > .jk-bar .jk-say { inset: auto 0 calc(100% + 4px) auto; }", css);
        Assert.Contains(".shell-head .top-acts > .jk-bar.top-key { display: var(--k, inline-grid); }", css);
    }
}
