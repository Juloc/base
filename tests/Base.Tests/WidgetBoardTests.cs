using System.Buffers;
using System.Text;
using Base.Ui;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Base.Tests;

/// <summary>The board of a start page (decision 1066): the markup for both devices, the arranging keys that work without script, and what a post says.</summary>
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
        Assert.Equal("<div class=\"wb-room\"><div class=\"wb-board\">"
            + "<div class=\"wb-card wb-w1 wb-n2 wb-b2\">body-a</div>"
            + "<div class=\"wb-card wb-w3 wb-n1 wb-b1\">body-b</div>"
            + "<div class=\"wb-card wb-w4 wb-nophone\">body-pc</div>"
            + "<div class=\"wb-card wb-nowide wb-n1 wb-b3\">body-ph</div></div></div>", html);
        Assert.Equal(["c/WidgetBoard.css"], uses.Files);
    }

    [Fact]
    public void A_card_without_a_body_or_without_a_device_is_left_out()
    {
        var html = R(new WidgetBoard(new BoardCard("empty", "Empty", null) { Wide = new(1, 1) }, new BoardCard("nowhere", "Nowhere", new Text("x")), Card("a", new(1, 1), null)));
        Assert.Equal("<div class=\"wb-room\"><div class=\"wb-board\"><div class=\"wb-card wb-w1 wb-nophone\">body-a</div></div></div>", html);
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

    /// <summary>Decision 1073: the columns follow the board's own room, the window only says which device's cards stand, and the keys never lie on a card's content.</summary>
    [Fact]
    public void Columns_follow_the_boards_room_and_the_keys_have_a_row_of_their_own()
    {
        var css = File.ReadAllText(Path.Combine(Root(), "src/Base.Ui/Components/WidgetBoard/WidgetBoard.css"));
        Assert.Contains("container: wb-board / inline-size", css);
        Assert.Contains("@container wb-board (max-width: 999.98px)", css);
        Assert.Contains("@container wb-board (max-width: 329.98px)", css);
        Assert.DoesNotContain("max-width: 1240px", css);
        Assert.Contains(".wb-tools { display: flex; order: -1;", css);
        Assert.DoesNotContain(".wb-tools { position: absolute", css);
    }

    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    // ---- arranging ----

    private static WidgetBoardEdit Edit(BoardDevice? device = null) => new("/start?edit=1", "/start",
        Card("a", new(1, 1), new(2, 2)), Card("b", new(2, 4), new(1, 1)), new BoardCard("empty", "Empty <&>", null) { Wide = new(3, 2) })
    {
        Device = device,
        Pool = [new("a", "Already there"), new("new", "New <one>")],
    };

    [Fact]
    public void Every_key_is_a_form_that_works_without_script()
    {
        var uses = new PageUses();
        var html = R(Edit(), uses);
        Assert.Contains("c/WidgetBoard.js", uses.Files);
        Assert.StartsWith("<b-swap data-parts=\"widget-board\"><b-widgetboard ", html);
        Assert.DoesNotMatch(@"\sstyle=", html);
        Assert.DoesNotMatch(@"\son[a-z]+=", html);
        Assert.Contains("<form method=\"post\" action=\"/start?edit=1\" data-form=\"width\" data-id=\"a\">", html);
        // the width key posts the next width, in a circle
        Assert.Matches("name=\"do\" value=\"width\">.*?name=\"id\" value=\"a\"><input type=\"hidden\" name=\"width\" value=\"2\">", html);
        Assert.Matches("name=\"id\" value=\"b\"><input type=\"hidden\" name=\"width\" value=\"1\">", html);
        // back and forward post the whole order as it would be; the ends cannot be pressed
        Assert.Contains("name=\"ids\" value=\"b a empty\"", html);
        Assert.Matches("data-swap-focus=\"back-a\"[^>]* disabled", html);
        Assert.Matches("data-swap-focus=\"forward-empty\"[^>]* disabled", html);
        Assert.Contains("<div class=\"wb-body\" inert>body-a</div>", html);
        Assert.Contains("<div class=\"wb-name\">Empty &lt;&amp;&gt;</div>", html);
        Assert.Contains("name=\"card\" value=\"new\"", html);
        Assert.DoesNotContain("Already there", html);
        Assert.Contains("data-auto", html);
    }

    [Fact]
    public void The_phone_shows_its_own_cards_in_its_own_order_and_widths()
    {
        var html = R(Edit(BoardDevice.Phone));
        Assert.Contains("wb-board wb-edit wb-as-phone", html);
        Assert.True(html.IndexOf("data-id=\"b\"", StringComparison.Ordinal) < html.IndexOf("data-id=\"a\"", StringComparison.Ordinal));
        Assert.DoesNotContain("data-id=\"empty\"", html);
        Assert.DoesNotContain("data-auto", html);
        Assert.Matches("name=\"id\" value=\"a\"><input type=\"hidden\" name=\"width\" value=\"1\">", html);
    }

    [Fact]
    public void The_edit_key_stands_only_with_an_address()
    {
        Assert.DoesNotContain("Change:", R(Edit()));
        var html = R(new WidgetBoardEdit("/s", "/s", Card("a", new(1, 1), null) with { EditHref = "/s?card=a" }) { OwnHref = "/s?card=new" });
        Assert.Contains("href=\"/s?card=a\"", html);
        Assert.Contains("href=\"/s?card=new\"", html);
    }

    private static FormData Post(params (string Name, string Value)[] fields) =>
        new(new FormCollection(fields.ToDictionary(f => f.Name, f => new StringValues(f.Value))));

    [Fact]
    public void A_post_says_what_is_asked()
    {
        var order = BoardChange.Read(Post(("do", "order"), ("device", "phone"), ("ids", "b a b x\"y")))!;
        Assert.Equal(BoardDo.Order, order.Do);
        Assert.Equal(BoardDevice.Phone, order.Device);
        Assert.Equal(["b", "a"], order.Ids);
        var width = BoardChange.Read(Post(("do", "width"), ("device", "pc"), ("id", "a"), ("width", "4")))!;
        Assert.Equal((BoardDo.Width, "a", 4), (width.Do, width.Id, width.Width));
        Assert.Equal("a", BoardChange.Read(Post(("do", "remove"), ("device", "pc"), ("id", "a")))!.Id);
        Assert.Equal("new", BoardChange.Read(Post(("do", "add"), ("device", "pc"), ("card", "new")))!.Card);
        Assert.Equal(BoardDo.Reset, BoardChange.Read(Post(("do", "reset"), ("device", "pc")))!.Do);
        Assert.Equal(BoardDevice.Phone, BoardChange.Read(Post(("do", "device"), ("device", "phone")))!.Device);
    }

    [Theory]
    [InlineData("order", "pc", "", "")]
    [InlineData("width", "phone", "a", "3")]
    [InlineData("width", "pc", "a", "0")]
    [InlineData("width", "pc", "", "2")]
    [InlineData("remove", "pc", "a b", "")]
    [InlineData("add", "pc", "", "")]
    [InlineData("delete", "pc", "a", "")]
    [InlineData("reset", "tv", "", "")]
    public void A_wrong_post_is_nothing(string what, string device, string id, string width) =>
        Assert.Null(BoardChange.Read(Post(("do", what), ("device", device), ("id", id), ("width", width))));

    [Fact]
    public void The_catalogues_board_arranges_each_device_apart()
    {
        var state = Base.Web.Catalogue.CatalogueBoard.Standard();
        void Press(params (string, string)[] fields) => Base.Web.Catalogue.CatalogueBoard.Apply(state, BoardChange.Read(Post(fields))!);
        Press(("do", "order"), ("device", "pc"), ("ids", "income worth"));
        Press(("do", "width"), ("device", "pc"), ("id", "income"), ("width", "3"));
        Press(("do", "remove"), ("device", "phone"), ("id", "worth"));
        var back = Base.Web.Catalogue.CatalogueBoard.Read(Base.Web.Catalogue.CatalogueBoard.Write(state));
        Assert.Equal(("income", 3), back.Pc[0]);
        Assert.Equal("worth", back.Pc[1].Id);
        Assert.DoesNotContain(back.Phone, x => x.Id == "worth");
        Press(("do", "add"), ("device", "phone"), ("card", "worth"));
        Assert.Equal(("worth", 2), state.Phone[^1]);
        Press(("do", "reset"), ("device", "pc"));
        Assert.Equal(Base.Web.Catalogue.CatalogueBoard.Standard().Pc, state.Pc);
    }
}
