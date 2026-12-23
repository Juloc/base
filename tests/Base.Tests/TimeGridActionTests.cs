using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;

namespace Base.Tests;

/// <summary>A tap on an empty time and the moving of blocks (decision 947): what the markup carries with and without them, and how the post is read.</summary>
public class TimeGridActionTests
{
    private static string Render(IComponent c, string? token = "tok")
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts([("l", "L"), .. Enumerable.Range(1, 7).Select(i => ("fmt.weekday." + i, "D" + i))]), token);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static readonly DayHead[] Days = [new(3, 23) { Date = new(2026, 12, 23) }, new(4, 24) { Date = new(2026, 12, 24) }];
    private static readonly TimeBlock Plain = new("Swim", 18 * 60, 60, 2, "/e/1");

    [Fact]
    public void Without_the_options_nothing_is_added()
    {
        foreach (var grid in new IComponent[] { new WeekGrid("l", Days, [(0, Plain)]), new WeekGrid("l", [new(3, 23), new(4, 24)], [(0, Plain)]), new DayRail("l", [Plain]), new DayRail("l", [Plain]) { Date = new(2026, 12, 23) } })
        {
            var html = Render(grid);
            Assert.DoesNotContain("data-", html);
            Assert.DoesNotContain("b-timegrid", html);
            Assert.DoesNotContain("<form", html);
        }
    }

    [Fact]
    public void A_slot_address_stands_on_each_column_with_its_date_and_needs_no_link()
    {
        var html = Render(new WeekGrid("l", Days, []) { SlotHref = "/new?day={date}&at={time}" });
        Assert.Contains("data-slot=\"/new?day=2026-12-23&amp;at={time}\" data-date=\"2026-12-23\"", html);
        Assert.Contains("data-slot=\"/new?day=2026-12-24&amp;at={time}\"", html);
        Assert.Contains("<b-timegrid hidden", html);
        Assert.DoesNotContain("<a ", html);
        var own = Render(new WeekGrid("l", [new(3, 23), new(4, 24)], []) { SlotHref = new SlotHref(column => $"/c{column}?at={{time}}") });
        Assert.Contains("data-slot=\"/c1?at={time}\"", own);
        Assert.Throws<ArgumentException>(() => Render(new DayRail("l", []) { SlotHref = "/new?day={date}" }));
    }

    [Fact]
    public void A_movable_block_has_a_form_with_the_token_and_cannot_be_dragged_as_a_link()
    {
        var move = Plain with { Move = new BlockMove("/move", "ev-1") { Fields = [("v", "3")] } };
        var html = Render(new WeekGrid("l", Days, [(1, move), (0, Plain)]));
        Assert.Matches("<a class=\"tg-block[^\"]*\" href=\"/e/1\" data-mv=\"0\" data-start=\"1080\" data-len=\"60\" draggable=\"false\">", html);
        Assert.Matches("<form[^>]*method=\"post\" action=\"/move\"[^>]*data-dialog", html);
        Assert.Matches("name=\"[^\"]+\" value=\"tok\"><input type=\"hidden\" name=\"id\" value=\"ev-1\"><input type=\"hidden\" name=\"v\" value=\"3\"><input type=\"hidden\" name=\"day\" value=\"\"><input type=\"hidden\" name=\"start\"", html);
        Assert.Single(Regex.Matches(html, "<form"));
        Assert.Throws<ArgumentException>(() => Render(new WeekGrid("l", [new(3, 23)], [(0, move)])));
    }

    [Theory]
    [InlineData("2026-12-23", "10:00", "11:15", 600, 675)]
    [InlineData("2026-12-23", "23:00", "24:00", 1380, 1440)]
    public void A_move_is_read(string day, string start, string end, int from, int to)
    {
        Assert.True(BlockMove.TryRead(Post(day, start, end), out var times));
        Assert.Equal(new BlockTimes("ev-1", DateOnly.ParseExact(day, "yyyy-MM-dd"), from, to), times);
    }

    [Theory]
    [InlineData("2026-13-01", "10:00", "11:00")]
    [InlineData("2026-12-23", "11:00", "11:00")]
    [InlineData("2026-12-23", "10:00", "24:15")]
    [InlineData("2026-12-23", "1:00", "11:00")]
    [InlineData("2026-12-23", "10:60", "11:00")]
    public void A_wrong_move_is_refused(string day, string start, string end) => Assert.False(BlockMove.TryRead(Post(day, start, end), out _));

    private static FormData Post(string day, string start, string end) =>
        new(new Microsoft.AspNetCore.Http.FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["id"] = "ev-1", ["day"] = day, ["start"] = start, ["end"] = end }));
}
