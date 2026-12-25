using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>A list of things with a few switches each (decision 1070): what each kind of cell writes, and which words a wide and a narrow table show.</summary>
public class SwitchTableTests
{
    private static string R(IComponent c, PageUses? uses = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Texts.Load(typeof(Page).Assembly)["en"], uses: uses);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static SwitchTable One(params SwitchCell[] cells) => new("table.actions", [.. cells.Select(_ => "common.undo")], [new SwitchRow("Health", cells)], "table.actions");

    /// <summary>The cells of the narrow table's second line (the same cells stand in the wide columns).</summary>
    private static string Narrow(string html) => Regex.Match(html, "<div class=\"t-sub-m t-own\">.*?</td>", RegexOptions.Singleline).Value;

    [Fact]
    public void A_pale_switch_is_off_disabled_and_named_for_a_screen_reader()
    {
        var html = R(One(SwitchCell.Pale));
        var input = Regex.Match(html, "<input[^>]*>").Value;
        Assert.Contains("role=\"switch\"", input);
        Assert.Contains("disabled", input);
        Assert.DoesNotContain("checked", input);
        Assert.Contains("aria-label=\"Undo, Health\"", input);
    }

    [Fact]
    public void A_key_cell_says_the_column_word_in_the_narrow_table_only()
    {
        var html = R(One(SwitchCell.Key(new Button("common.save", ButtonKind.Tonal))));
        Assert.Contains("<div class=\"switch-cell switch-key\"><span class=\"switch-word\">Undo</span>", Narrow(html));
        var css = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "SwitchTable", "SwitchTable.css"));
        // hidden in a wide table, shown in a narrow one
        Assert.Contains("\n.switch-word { display: none; }", css);
        var narrow = css[css.IndexOf("@container t-table (max-width: 639px)", StringComparison.Ordinal)..];
        Assert.Contains(".switch-word { display: inline; font-size: 15px; font-weight: 600;", narrow);
        Assert.Contains(".t-sub-m:has(.switch-none) { display: none; }", narrow);
    }

    [Fact]
    public void A_waiting_row_says_so_once_and_keeps_both_lines_and_nothing_is_marked()
    {
        var uses = new PageUses();
        var waiting = R(One(SwitchCell.Waiting, SwitchCell.Waiting), uses);
        Assert.Single(Regex.Matches(Narrow(waiting), "loading"));
        Assert.DoesNotContain("switch-none", waiting);
        Assert.Contains("c/SwitchTable.css", uses.Files);
        Assert.Contains("switch-cell switch-none", R(One(SwitchCell.None, SwitchCell.Pale)));
    }

    [Fact]
    public void A_row_has_one_cell_per_column() =>
        Assert.Throws<ArgumentException>(() => R(new SwitchTable("table.actions", ["common.undo", "common.undo"], [new SwitchRow("x", [SwitchCell.None])], "table.actions")));
}
