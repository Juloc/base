using System.Buffers;
using System.Text;
using Base.Ui;
using Base.Web;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>Rows by days with signs to tick (decision 1050): the words of every state, a form that works without script, the swap of one row, and nothing written for what a row does not use.</summary>
public class DayMarksTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Catalogue).Assembly);

    private static readonly IReadOnlyDictionary<string, TextSet> Own = Texts.Load(["de", "en", "id"], typeof(DayMarks).Assembly);

    private static string Render(IComponent c, PageUses? uses = null, string lang = "en")
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, lang == "id" ? Own[lang] : Real[lang], "tok-123", null, uses);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static readonly DayHead[] Two = [new(1, 21), new(2, 22, true)];

    private static MarkRow Row(string id, params DayMark[] cells) => new(id, "Walk") { Cells = cells };

    private static DayMarks One(MarkRow row) => new("common.save", Two, [row]);

    [Theory]
    [InlineData(MarkState.Done, "dm-done", "done", "selesai", "erledigt")]
    [InlineData(MarkState.Planned, "dm-planned", "planned", "direncanakan", "geplant")]
    [InlineData(MarkState.Skipped, "dm-skipped", "skipped", "dilewati", "ausgelassen")]
    [InlineData(MarkState.Missed, "dm-missed", "missed", "terlewat", "verpasst")]
    [InlineData(MarkState.None, "dm-none", "nothing planned", "tidak ada rencana", "nichts geplant")]
    [InlineData(MarkState.Conflict, "dm-conflict", "does not fit", "tidak muat", "passt nicht")]
    public void Every_state_has_a_shape_and_words_in_three_languages(MarkState state, string cls, string en, string id, string de)
    {
        var part = One(Row("w", new DayMark(state), new DayMark(MarkState.None)));
        var html = Render(part);
        Assert.Contains($"<span class=\"dm-mk {cls}\" aria-hidden=\"true\">", html);
        Assert.Contains($"role=\"img\" aria-label=\"Walk, Monday 21, {en}\"", html);
        Assert.Contains($", {id}\"", Render(part, lang: "id"));
        Assert.Contains($", {de}\"", Render(part, lang: "de"));
    }

    [Fact]
    public void A_sign_with_an_action_is_a_post_form_that_swaps_only_its_row()
    {
        var uses = new PageUses();
        var tick = new DayMark(MarkState.Done) { Note = "07:30", Action = "/habits/tick", Fields = [("row", "w"), ("day", "1")] };
        var html = Render(One(Row("w", tick, new DayMark(MarkState.Planned) { Note = "1/3", Words = "one of three", Action = "/habits/tick" })), uses);
        Assert.Contains("<div class=\"dm-row cat-0\" role=\"rowgroup\" data-swap=\"dm-w\">", html);
        Assert.Contains("<b-swap data-parts=\"dm-w\"><form method=\"post\" action=\"/habits/tick\">", html);
        Assert.Contains($"name=\"{Base.Service.RequestChecks.TokenField}\" value=\"tok-123\"", html);
        Assert.Contains("<input type=\"hidden\" name=\"row\" value=\"w\"><input type=\"hidden\" name=\"day\" value=\"1\">", html);
        Assert.Contains("<button class=\"dm-sg\" type=\"submit\" data-swap-focus=\"dm-w.0\" aria-label=\"Walk, Monday 21, done, 07:30\" title=\"Walk, Monday 21, done, 07:30\" aria-pressed=\"true\">", html);
        Assert.Contains("aria-label=\"Walk, Tuesday 22, planned, one of three\"", html);
        Assert.Contains("aria-pressed=\"false\"", html);
        Assert.Contains("<span class=\"dm-note\" aria-hidden=\"true\">1/3</span>", html);
        Assert.Contains("c/Swap.js", uses.Files);
        Assert.Contains("c/DayMarks.css", uses.Files);
    }

    [Fact]
    public void A_table_with_the_head_of_the_week_grid()
    {
        var html = Render(One(Row("w", new DayMark(MarkState.None), new DayMark(MarkState.None))));
        Assert.Contains("<div class=\"card dm dm-n2\" role=\"table\"", html);
        Assert.Equal(4, html.Split("role=\"columnheader\"").Length - 1);
        Assert.Contains("<div class=\"gd today\" aria-current=\"date\"><span class=\"gd-w\">Tue</span><b class=\"gd-n\">22</b></div>", html);
        Assert.Contains("class=\"dm-cell today\" role=\"cell\"", html);
    }

    [Fact]
    public void Nothing_is_written_for_what_a_row_does_not_use()
    {
        var uses = new PageUses();
        var html = Render(One(Row("w", new DayMark(MarkState.None), new DayMark(MarkState.None))), uses);
        foreach (var no in new[] { "<form", "<button", "<a ", "b-swap", "dm-sym", "dm-sub", "dm-under", "dm-tint", "meter", "keyed", "pale", " sel" }) Assert.DoesNotContain(no, html);
        Assert.Equal(["c/TimeGrid.css", "c/DayMarks.css"], uses.Files);
        // and a page without the part links none of its file
        var other = new PageUses();
        Render(new TickButton("/t", false, "common.save"), other);
        Assert.DoesNotContain("c/DayMarks.css", other.Files);
    }

    [Fact]
    public void The_end_the_line_under_a_row_a_pale_row_and_the_open_row()
    {
        var row = new MarkRow("w", "Walk")
        {
            Sub = "daily", Href = "/h/w", Dialog = true, Icon = Ic.Activity, Cat = 3, Pale = true, Selected = true,
            Cells = [new DayMark(MarkState.Conflict) { Href = "/h/w/1", Dialog = true }, new DayMark(MarkState.None)],
            End = new MarkEnd("2 of 5", 2, 5), Under = new T("common.cancel"),
        };
        var html = Render(One(row));
        Assert.Contains("class=\"dm-row cat-3 pale sel\"", html);
        Assert.Contains("<a class=\"dm-who\" href=\"/h/w\" data-dialog aria-current=\"true\">", html);
        Assert.Contains("<a class=\"dm-sg\" href=\"/h/w/1\"", html);
        Assert.Contains("aria-label=\"Walk\"", html);
        Assert.Contains("<span aria-hidden=\"true\">2 of 5</span>", html);
        Assert.Contains("<span class=\"dm-tint dm-c2\" aria-hidden=\"true\"></span><div class=\"dm-full\" role=\"cell\" aria-colspan=\"4\">", html);
        var keyed = Render(One(Row("w", new DayMark(MarkState.None), new DayMark(MarkState.None)) with { End = new MarkEnd(new T("common.save")) }));
        Assert.Contains("class=\"dm-row cat-0 keyed\"", keyed);
    }

    [Fact]
    public void Words_of_the_data_are_encoded_and_an_id_must_be_a_name()
    {
        var row = new MarkRow("w", "<b>\"x\"") { Sub = "<i>", Cells = [new DayMark(MarkState.Done) { Note = "<n>", Action = "/t", Fields = [("a", "\"<")] }, new DayMark(MarkState.None)] };
        var html = Render(One(row));
        foreach (var raw in new[] { "<b>\"x", "<i>", "<n>", "\"<" }) Assert.DoesNotContain(raw, html);
        Assert.Contains("&lt;b&gt;", html);
        var cells = new[] { new DayMark(MarkState.None), new DayMark(MarkState.None) };
        foreach (var bad in new[] { "A", "a b", "\"x", new string('a', 38) }) Assert.Throws<ArgumentException>(() => Render(One(Row(bad, cells))));
        Assert.Throws<ArgumentException>(() => Render(new DayMarks("common.save", Two, [Row("w", cells), Row("w", cells)])));
        Assert.Throws<ArgumentException>(() => Render(One(Row("w", new DayMark(MarkState.None)))));                                   // a cell too few
        Assert.Throws<ArgumentException>(() => Render(One(Row("w", new DayMark(MarkState.None) { Action = "/a", Href = "/b" }, cells[1]))));
        Assert.Throws<ArgumentException>(() => Render(new DayMarks("common.save", [], [])));
    }

    [Fact]
    public void The_small_form_says_each_sign_and_has_no_head_no_end_and_no_key()
    {
        DayHead[] days = [.. Enumerable.Range(1, 7).Select(i => new DayHead(i, i, false))];
        DayMark[] cells = [new(MarkState.Done), new(MarkState.Missed), new(MarkState.Skipped), new(MarkState.Planned), new(MarkState.None), new(MarkState.Done), new(MarkState.Done)];
        var html = Render(new DayMarks("common.save", days, [new MarkRow("w49", "Week 49") { Cat = 3, Cells = cells }]) { Small = true });
        Assert.Contains("class=\"dm-small dm-n7\"", html);
        Assert.DoesNotContain("dm-head", html); Assert.DoesNotContain("dm-end", html); Assert.DoesNotContain("<button", html); Assert.DoesNotContain("card", html);
        Assert.Contains("dm-small-row cat-3", html);
        Assert.Equal(7, System.Text.RegularExpressions.Regex.Matches(html, "class=\"dm-small-cell\"").Count);
        Assert.Throws<ArgumentException>(() => Render(new DayMarks("common.save", days, [new MarkRow("w49", "x") { Cells = [.. cells.Select(c => c with { Action = "/tick" })] }]) { Small = true }));
    }

    [Fact]
    public void A_row_with_a_panel_beside_it_has_a_second_way_for_a_very_wide_window()
    {
        DayHead[] days = [new DayHead(1, 1, false)];
        MarkRow row = new("a", "Walk") { Cells = [new(MarkState.None)], Href = "/r/1", Dialog = true };
        Assert.DoesNotContain("dm-wide", Render(new DayMarks("common.save", days, [row])));
        var html = Render(new DayMarks("common.save", days, [row with { WideHref = "/p?r=1" }]));
        Assert.Contains("<a class=\"dm-who dm-not-wide\" href=\"/r/1\" data-dialog", html);
        Assert.Contains("<a class=\"dm-who dm-wide\" href=\"/p?r=1\">", html);
    }
}
