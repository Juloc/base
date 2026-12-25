using System.Buffers;
using System.Text;
using Base.Ui;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Base.Tests;

/// <summary>The board of a start page (decision 1063): the markup for both devices, the arranging keys that work without script, and what a post says.</summary>
public class WidgetBoardTests
{
    private static string R(IComponent c, PageUses? uses = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Texts.Load(typeof(Page).Assembly)["en"], uses: uses);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static BoardCard Card(string id, BoardPlace? wide, BoardPlace? phone, IComponent? body = null) => new(id, "Name " + id, body ?? new Text("body-" + id)) { Wide = wide, Phone = phone };

    [Fact]
    public void One_markup_holds_both_devices_by_classes()
    {
        var uses = new PageUses();
        var html = R(new WidgetBoard(
            Card("b", new(2, 3), new(1, 1)),
            Card("a", new(1, 1), new(2, 2)),
            Card("pc", new(3, 4), null),
            Card("ph", null, new(3, 1))), uses);
        Assert.Equal("<div class=\"wb-board\">"
            + "<div class=\"wb-card wb-w1 wb-n2 wb-b2\">body-a</div>"
            + "<div class=\"wb-card wb-w3 wb-n1 wb-b1\">body-b</div>"
            + "<div class=\"wb-card wb-w4 wb-nophone\">body-pc</div>"
            + "<div class=\"wb-card wb-nowide wb-n1 wb-b3\">body-ph</div></div>", html);
        Assert.Equal(["c/WidgetBoard.css"], uses.Files);
    }

    [Fact]
    public void A_card_without_a_body_or_without_a_device_is_left_out()
    {
        var html = R(new WidgetBoard(new BoardCard("empty", "Empty", null) { Wide = new(1, 1) }, new BoardCard("nowhere", "Nowhere", new Text("x")), Card("a", new(1, 1), null)));
        Assert.Equal("<div class=\"wb-board\"><div class=\"wb-card wb-w1 wb-nophone\">body-a</div></div>", html);
    }

    [Fact]
    public void A_wrong_card_is_refused()
    {
        Assert.Throws<ArgumentException>(() => R(new WidgetBoard(Card("a b", new(1, 1), null))));
        Assert.Throws<ArgumentException>(() => R(new WidgetBoard(Card("a", new(1, 1), null), Card("a", new(2, 1), null))));
        Assert.Throws<ArgumentOutOfRangeException>(() => R(new WidgetBoard(Card("a", new(1, 5), null))));
        Assert.Throws<ArgumentOutOfRangeException>(() => R(new WidgetBoard(Card("a", null, new(1, 3)))));
        Assert.Throws<ArgumentException>(() => R(new WidgetBoard([.. Enumerable.Range(0, 49).Select(i => Card("c" + i, new(i, 1), null))])));
    }
}
