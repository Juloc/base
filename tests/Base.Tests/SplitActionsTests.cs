using Base.Ui;

namespace Base.Tests;

/// <summary>The actions of a row of a SplitList (decision 1178): which of them a row gets, and that its form says the row and the action.</summary>
public partial class SplitViewTests
{
    private static SplitActions Acts() => new("/mail/act",
        new SplitAction("read", "t.today", Ic.Eye) { When = r => r.Id == "1" },
        new SplitAction("unread", "t.today", Ic.EyeOff) { When = r => r.Id != "1" },
        new SplitAction("star", "t.today", Ic.Star), new SplitAction("archive", "t.today", Ic.Archive), new SplitAction("move", "t.today", Ic.Folder), new SplitAction("delete", "t.today", Ic.Trash));

    [Fact]
    public void A_row_gets_the_actions_that_hold_for_it_and_only_four_as_keys()
    {
        var html = Whole(new SplitList("/mail", "t.today", [new("1", "/mail/1", "Ann", "x")]) { Actions = Acts() });
        Assert.Contains("action=\"/mail/act\"", html);
        Assert.Contains("name=\"m\" value=\"1\"", html);
        Assert.Contains("value=\"read\"", html);
        Assert.DoesNotContain("value=\"unread\"", html);
        Assert.Equal(1, html.Split("split-more").Length - 1);
        Assert.DoesNotContain("split-acts", Whole(new SplitList("/mail", "t.today", [new("1", "/mail/1", "Ann", "x")])));
    }
}
