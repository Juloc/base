using Base.Ui;

namespace Base.Tests;

/// <summary>What a writing window needs of the parts: files a form already has, an action that opens a file field, a quiet fold, the field to start in and a tag that fits its column.</summary>
public class WindowFitTests
{
    private static readonly TextSet Words = HtmlWriterTests.Texts(("t.l", "Files"), ("drop.remove", "Remove {name}"), ("window.shrink", "Shrink"), ("window.full", "Full"), ("window.restore", "Restore"), ("window.more", "More"),
        ("drop.size_b", "{n} B"), ("drop.size_k", "{n} KB"), ("drop.size_m", "{n} MB"), ("pick.choose", "Choose"), ("common.close", "Close"));

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), Words);

    [Fact]
    public void A_field_without_held_files_has_no_keep_fields_and_an_empty_hidden_row()
    {
        var html = Render(FilePick.Field("files", "t.l"));
        Assert.DoesNotContain("files.keep", html);
        Assert.Contains("pick-chips\" role=\"list\" hidden", html);
        Assert.DoesNotContain("data-bare", html);
    }

    [Fact]
    public void Held_files_are_chips_with_a_ticked_box_a_size_and_a_cross_and_their_words_stay_text()
    {
        var html = Render(FilePick.Field("files", "t.l", [new HeldFile("12:a\"b", "<img src=x>\".pdf", 84 * 1024)], bare: true));
        Assert.Contains("data-bare", html);
        Assert.Contains("type=\"checkbox\" name=\"files.keep\" value=\"12:a&quot;b\" checked", html);
        Assert.Contains("&lt;img src=x&gt;", html);
        Assert.DoesNotContain("<img", html);
        Assert.Contains("class=\"chip-x\" type=\"button\"", html);
        Assert.Matches("class=\"pick-size\">86[^<]{0,8}kB<", html);
        Assert.DoesNotContain("role=\"list\" hidden", html);
    }

    [Fact]
    public void A_file_action_of_the_window_is_a_plain_button_for_the_field_and_sends_nothing()
    {
        var window = new FloatWindow { Key = "d1", TitleText = "T", Body = FilePick.Field("files", "t.l"), Actions = [new("t.l", Ic.Paperclip) { PickField = "files" }] };
        var html = Render(new FloatWindowView(window, FloatState.Open) { Inline = true });
        Assert.Contains("cw-pick\" type=\"button\" data-pick=\"pick-files\"", html);
        Assert.Throws<ArgumentException>(() => Render(new FloatWindowView(window with { Actions = [new("t.l", Ic.Paperclip) { PickField = "a b" }] }, FloatState.Open) { Inline = true }));
    }

    [Fact]
    public void A_quiet_fold_is_one_line_without_a_card_and_is_open_when_asked()
    {
        var closed = Render(new FoldCard("t.l", new El(Tag.P)) { Quiet = true });
        Assert.Contains("<details class=\"more-toggle fold-quiet\">", closed);
        Assert.DoesNotContain("panel", closed);
        Assert.Contains("<details class=\"more-toggle fold-quiet\" open>", Render(new FoldCard("t.l", new El(Tag.P)) { Quiet = true, Open = true }));
    }

    [Fact]
    public void The_field_to_start_in_is_marked()
    {
        Assert.Contains("data-first", Render(new FormControl("text", "t.l", FormState.Empty, ControlKind.Multiline).First()));
        Assert.DoesNotContain("data-first", Render(new FormControl("text", "t.l", FormState.Empty, ControlKind.Multiline)));
    }

    [Fact]
    public void A_tag_that_fits_its_column_has_the_class()
    {
        Assert.Contains("class=\"badge no fit\"", Render(new Badge("t.l", BadgeKind.Neutral) { Fit = true }));
        Assert.Contains("class=\"badge no\"", Render(new Badge("t.l", BadgeKind.Neutral)));
    }

    [Fact]
    public void The_full_screen_key_and_its_way_back_are_the_two_diagonal_arrows()
    {
        var html = Render(new FloatWindowView(new FloatWindow { Key = "d1", TitleText = "T", Body = new El(Tag.P) }, FloatState.Open) { Inline = true });
        Assert.Matches("cw-tofull(?:(?!</button>).)*#expand", html);
        Assert.Matches("cw-toopen(?:(?!</button>).)*#collapse", html);
        Assert.True(IconSprite.Has(Ic.Expand) && IconSprite.Has(Ic.Collapse));
    }

    [Fact]
    public void A_wide_column_has_its_class_and_links_its_part_file()
    {
        var css = File.ReadAllText(Path.Combine(Repo.Path_("src", "Base.Ui"), "Components", "Table", "TableWide.css"));
        Assert.Contains("th.c-w-w { width: 12rem; }", css);
        Assert.Contains("th.c-w-w { width: 18rem; }", css);
    }

    [Fact]
    public void An_action_whose_answer_is_a_question_is_marked_for_the_dialog()
    {
        var window = new FloatWindow { Key = "d1", TitleText = "T", Body = new El(Tag.P), FormId = "f", Actions = [new("t.l", Ic.Trash, WindowActionKind.Quiet) { Action = "/x", Dialog = true }] };
        Assert.Contains("formaction=\"/x\" data-dialog", Render(new FloatWindowView(window, FloatState.Open) { Inline = true }));
    }
}
