using Base.Ui;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Base.Tests;

/// <summary>The parts of a task page (decision 935): what the server writes, what it refuses and what it reads back.</summary>
public class TaskPartsTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> All = Texts.Load(typeof(Page).Assembly);

    private static string Write(IComponent part) => HtmlWriterTests.Render((ref Html h) => part.Write(ref h), All["en"]);

    private static readonly DateOnly Today = new(2027, 1, 15);

    [Fact]
    public void A_date_tile_says_in_words_what_its_colour_says()
    {
        Assert.Contains("datetile due", Write(new DateTile(Today, Today)));
        Assert.Contains("overdue", Write(new DateTile(Today.AddDays(-1), Today)));
        Assert.Contains("datetile soon", Write(new DateTile(Today.AddDays(2), Today)));
        var later = Write(new DateTile(Today.AddDays(3), Today));
        Assert.DoesNotContain("soon", later);
        Assert.Contains("Monday", later);       // the whole date for a reader
        Assert.DoesNotContain("datetile due", Write(new DateTile(Today, Today) { Quiet = true }));
    }

    [Fact]
    public void A_picture_of_another_server_is_refused()
    {
        foreach (var bad in new[] { "https://example.com/a.png", "//example.com/a.png", "/a/../b.png" })
        {
            Assert.Throws<ArgumentException>(() => Write(new PictureChoice("s", "common.save", FormState.Empty, [new("a", "A", bad)])));
            Assert.Throws<ArgumentException>(() => Write(new GroupColumns([new("A", []) { Picture = bad }])));
        }
        Assert.Contains("checked", Write(new PictureChoice("s", "common.save", FormState.Empty, [new("a", "A", "/a.png")], "a")));
    }

    [Theory]
    [InlineData("", "", "")]
    [InlineData("09:40", "", "09:40")]
    [InlineData("other", "10:07", "10:07")]
    [InlineData("other", "", "")]
    [InlineData("other", "25:00", null)]
    [InlineData("soon", "", null)]
    public void The_time_of_a_post_is_the_list_or_the_free_field(string list, string free, string? expected) =>
        Assert.Equal(expected, TimePick.Read(new FormData(new FormCollection(new Dictionary<string, StringValues> { ["time"] = list, ["time_other"] = free })), "time"));

    [Fact]
    public void A_time_that_is_not_offered_stands_in_the_free_field()
    {
        var html = Write(new TimePick("time", "common.save", FormState.Empty, [new(9, 40)], "10:07"));
        Assert.Contains("value=\"other\" selected", html);
        Assert.Contains("value=\"10:07\"", html);
    }

    [Fact]
    public void An_open_calendar_sends_the_days_of_every_choice_and_keeps_the_native_field()
    {
        var html = Write(new FormControl("due", "common.save", FormState.Empty, ControlKind.Date)
            .OpenCalendar().MarksFollow("subject", "common.save", new MarkSet("a", "A", [Today, Today.AddDays(7)])));
        Assert.Contains("type=\"date\"", html);
        Assert.Contains("data-follow=\"subject\"", html);
        Assert.Contains("data-marked=\"2027-01-15 2027-01-22\"", html);
        Assert.Throws<InvalidOperationException>(() => new FormControl("x", "common.save", FormState.Empty, ControlKind.Date).MarksFollow("s", "k"));
    }

    [Fact]
    public void Day_columns_mark_today_past_and_empty_days()
    {
        var html = Write(new DayColumns([new(Today.AddDays(-1), []), new(Today, [new Text("card")], "Practice")], Today));
        Assert.Contains("daycol past empty-day", html);
        Assert.Contains("daycol today", html);
        Assert.Contains("Practice", html);
    }

    [Fact]
    public void A_tick_cell_without_options_is_the_cell_it_was_and_a_tag_stands_inside_the_text_side()
    {
        var plain = Write(new TickCell("t", "/x", "/y", "common.save"));
        Assert.StartsWith("<span class=\"tick-cell\"", plain);
        Assert.DoesNotContain("tick-body", plain);
        var rich = Write(new TickCell("t", "/x", "/y", "common.save") { Tag = new Text("soon"), Meter = new Meter(1, 2) { Bare = true } });
        Assert.StartsWith("<div class=\"tick-cell\"", rich);
        Assert.True(rich.IndexOf("tick-body", StringComparison.Ordinal) > rich.IndexOf("tick-button", StringComparison.Ordinal));
        Assert.True(rich.IndexOf("tick-meter", StringComparison.Ordinal) < rich.IndexOf("</a>", StringComparison.Ordinal));
    }

    /// <summary>A class of a new part must not be one another part has: ".pick" once styled the month grid of every date picker and the rows of a choosing list.</summary>
    [Fact]
    public void The_picture_choice_styles_only_classes_of_its_own()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "PictureChoice", "PictureChoice.css");
        Assert.DoesNotMatch(@"\.(pick|picks)(?![-\w])", css);
    }
}
