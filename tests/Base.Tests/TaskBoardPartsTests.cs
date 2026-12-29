using Base.Ui;

namespace Base.Tests;

/// <summary>The task board and the parts beside it (decision 1147): the card row, the board and its days, a tab with a mark, a proposed change.</summary>
public class TaskBoardPartsTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts([("nav", "Nav"), ("tick", "Done"), ("row.back", "Back"), ("row.on", "On"), ("row.more", "More")]));

    private static TaskRow Card(bool card) => new(new TickCell("Gutters", "/x", "/x/done", "tick") { Meta = [new("Home", Ic.Folder, TickPartKind.Label, 3)] }) { Card = card };

    [Fact]
    public void A_card_row_says_so_on_the_item_the_row_and_its_label_and_a_plain_row_does_not()
    {
        var card = Render(Card(true));
        Assert.Contains("<li class=\"task-li as-card\">", card);
        Assert.Contains("class=\"row task-row as-card\"", card);
        Assert.Contains("class=\"badge cat-soft cat-3 bare\"", card);
        var plain = Render(Card(false));
        Assert.DoesNotContain("as-card", plain);
        Assert.DoesNotContain("bare", plain);
    }

    [Fact]
    public void A_board_wraps_what_follows_the_past_and_a_board_of_groups_does_not()
    {
        BoardColumn[] columns = [new("older", new Text("Late"), [Card(true)]) { Time = BoardTime.Past }, new("today", new Text("Today"), [Card(true)]) { Time = BoardTime.Now, Count = 1 }];
        var days = Render(new ColumnBoard(columns));
        Assert.Contains("class=\"board swipe cols cboard cb-n2\"", days);
        Assert.Contains("cb-col cb-past", days);
        Assert.True(days.IndexOf("cb-rest", StringComparison.Ordinal) > days.IndexOf("cb-past", StringComparison.Ordinal));
        var groups = Render(new ColumnBoard(columns) { Groups = true });
        Assert.DoesNotContain("cb-rest", groups);
        Assert.Contains("cboard cb-groups cb-few cb-n2", groups);
        Assert.Contains("id=\"g-older\"", groups);
        var none = Render(new ColumnBoard());
        Assert.Contains("cb-rest", none);
    }

    [Fact]
    public void A_tab_shows_its_mark_and_number_and_a_panel_says_that_it_fills()
    {
        var html = Render(new TabPanel(new Tabs("nav", new NavLink("/a", "", true) { Text = "<Sam>", Mark = new CatMark("user", 3), Count = 4 }), new Text("x")) { Fill = true });
        Assert.Contains("class=\"tab-panel fill\"", html);
        Assert.Contains("<a class=\"tabbar-item\"", html);
        Assert.Contains("cat-mark tint cat-3", html);
        Assert.Contains("<span class=\"tabbar-note\">4</span>", html);
        Assert.DoesNotContain("<Sam>", html);
    }

    [Fact]
    public void A_mark_without_words_is_hidden_and_what_a_card_holds_is_encoded()
    {
        var card = new ReviewCard(new Text(""), "<b>", new Text(""))
        {
            Marks = [new ReviewMark("t", "", new ReviewUndo("reset", "t", "Back")), new ReviewMark("a", "new list", new ReviewUndo("reset", "a", "Back")) { ByAi = true, Replaces = true }],
            Data = [("tidy-task", "today")],
        };
        var html = Render(card);
        Assert.DoesNotContain("<b>", html);
        Assert.Contains("data-mark=\"t\" hidden", html);
        Assert.Contains("class=\"rv-mark by-ai\" data-mark=\"a\" data-replaces=\"\"", html);
        Assert.Contains("data-tidy-task=\"today\"", html);
    }
}
