using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The list with entries over several days (<c>Agenda.Runs</c>).</summary>
public class AgendaRunsTests
{
    private static readonly Dictionary<string, string> Words = new()
    {
        ["agenda.running"] = "{title} is on", ["agenda.day"] = "{month} {day}", ["agenda.days"] = "{month} {from} to {to}",
    };

    private static readonly DateOnly Today = new(2026, 12, 24);

    private static DateOnly D(int day) => new(2026, 12, day);

    private static string Render(IComponent c)
    {
        var words = new Dictionary<string, string>(Words) { ["l"] = "l" };
        for (var i = 1; i <= 7; i++) words["fmt.weekday." + i] = "Wd" + i;
        for (var i = 1; i <= 12; i++) { words["fmt.month." + i] = "Mon" + i; words["day.mon." + i] = "Month" + i; }
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts([.. words.Select(p => (p.Key, p.Value))]), null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static AgendaRun Run(string key, int from, int to, string title = "Holiday") => new(key, title, "to the end", 3, D(from), D(to), "/e/" + key);

    private static Agenda List(IReadOnlyList<AgendaRun>? runs, params AgendaDay[] days) => new("l", Today, days) { Runs = runs, RunsFrom = D(24), RunsTo = D(31), Id = "sa" };

    private static AgendaDay Day(int day, int entries = 1) => new(D(day), [.. Enumerable.Range(0, entries).Select(i => new AgendaEntry("E" + i, "10:00", 1, "/e"))], "/d/" + day);

    private static int Count(string html, string text) => html.Split(text).Length - 1;

    [Fact]
    public void Without_runs_the_list_is_written_character_for_character_as_before()
    {
        var html = Render(new Agenda("l", Today, [Day(24), new(D(26), [new AgendaEntry("B", "11:00", 2) { Place = "Hall", Selected = true, Edge = 3 }])]));
        Assert.Equal("""<section class="card sched" aria-label="l"><h2 class="sm-title">Month12 2026</h2><div class="srow"><a class="sd today" aria-current="date" href="/d/24"><span class="sd-w">Wd4</span><b class="sd-n">24</b></a><div class="se-list"><a class="se cat-1" href="/e"><b>E0</b><span>10:00</span></a></div></div><div class="srow"><div class="sd"><span class="sd-w">Wd6</span><b class="sd-n">26</b></div><div class="se-list"><div class="se cat-2 edged edge-3" aria-current="true"><b>B</b><span>11:00</span><span class="se-place">Hall</span></div></div></div></section>""", html);
    }

    [Fact]
    public void A_run_is_one_cell_over_its_rows_named_once_and_its_quiet_days_are_one_row()
    {
        var html = Render(List([Run("a", 24, 31)], Day(24, 2), Day(28)));
        Assert.Equal(1, Count(html, "class=\"sa-name\""));
        Assert.Contains("Holiday · to the end</span>", html);
        Assert.Contains("<table class=\"sa\" role=\"presentation\" id=\"sa\">", html);
        // 24, 25 to 27, 28, 29 to 31 and the month's name above: the cell starts at the day
        Assert.Contains("rowspan=\"4\" data-run=\"a\"><a class=\"sa-band cat-3 sa-s sa-e\"", html);
        Assert.Contains(">Mon12 25 to 27</p>", html);
        Assert.Contains(">Mon12 29 to 31</p>", html);
        Assert.Equal(4, Count(html, ">Holiday is on</span>"));
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public void An_empty_first_day_says_when_the_band_is_that_has_only_its_title()
    {
        Assert.Contains("<div class=\"se-list\"><p class=\"sa-still\">to the end</p></div>", Render(List([Run("f", 26, 28, "Fair")], Day(24))));
        Assert.DoesNotContain("sa-still\">to the end", Render(List([Run("f", 26, 28, "Fair")], Day(24), Day(26))));          // something stands there
        Assert.DoesNotContain("sa-still\">to the end", Render(List([Run("a", 24, 31)], Day(27), Day(28), Day(29))));           // the band says it itself
    }

    [Fact]
    public void A_short_band_is_colour_only_with_its_title_beside_it_and_a_third_run_is_an_entry()
    {
        var html = Render(List([Run("a", 24, 31), Run("b", 24, 31, "Work"), Run("c", 24, 31, "Third"), Run("d", 27, 27, "Short")], Day(24)));
        Assert.DoesNotContain("data-run=\"c\"", html);
        Assert.Contains("<b>Third</b><span>to the end</span>", html);
        var lanes = Agenda.LanesOf([Run("a", 24, 26), Run("b", 25, 28), Run("d", 27, 31)]);
        Assert.Equal((0, 1, 0), (lanes["a"], lanes["b"], lanes["d"]));
        var small = Render(List([Run("s", 26, 26, "A rather long title of a short entry")], Day(24)));
        Assert.Contains("tabindex=\"-1\" aria-hidden=\"true\"></a>", small);
        Assert.Contains("<b>A rather long title of a short entry</b>", small);
    }

    [Fact]
    public void A_later_piece_keeps_the_lane_names_the_run_no_second_time_and_ends_are_flat_where_it_goes_on()
    {
        var first = Render(List([Run("a", 24, 31)], Day(24)));
        Assert.Contains("sa-s sa-e", first);
        var longer = new[] { Run("a", 20, 31), Run("b", 26, 30, "Fair") };
        var piece = Render(new Agenda("l", Today, [Day(27)]) { Runs = longer, RunsFrom = D(24), RunsTo = D(28), After = D(23), Lanes = new Dictionary<string, int> { ["a"] = 1, ["gone"] = 0 } });
        Assert.StartsWith("<table class=\"sa\" role=\"presentation\" data-id=\"sa-2026-12-24\">", piece);
        Assert.DoesNotContain("<section", piece);
        Assert.Equal(1, Count(piece, "class=\"sa-name\""));                       // the run that begins here, not the one that goes on
        Assert.Contains("data-run=\"a\"><a class=\"sa-band cat-3\" ", piece);       // both ends flat
        Assert.Equal((1, 0), (Agenda.LanesOf(longer, new Dictionary<string, int> { ["a"] = 1 })["a"], Agenda.LanesOf(longer, new Dictionary<string, int> { ["a"] = 1 })["b"]));
    }
}
