using Base.Ui;

namespace Base.Tests;

/// <summary>PhotoGrid, YearRail and MemoryRow (decision 920): what they write, what they refuse, the shape classes and the form of choosing without script.</summary>
public class PhotoGridTests
{
    private static readonly TextSet Words = HtmlWriterTests.Texts(("photo.grid", "Pictures"), ("photo.favourite", "Favourite"), ("photo.video", "Video"), ("photo.years", "Years"),
        ("table.select", "Select"), ("table.selected", "{n} selected"), ("table.done", "Done"), ("table.clear", "Clear"), ("common.delete", "Delete"));

    private static string Render(IComponent part) => HtmlWriterTests.Render((ref Html h) => part.Write(ref h), Words);

    private static PhotoTile Tile(int width = 400, int height = 300, string? value = null) => new("/p/1", "/t/1.webp", "A picture", width, height) { Value = value };

    private static PhotoGrid Grid(params PhotoTile[] tiles) => new([new PhotoDay("Today", null, tiles)]);

    [Theory]
    [InlineData(400, 300, "ph-r135")]
    [InlineData(300, 400, "ph-r75")]
    [InlineData(1600, 900, "ph-r180")]
    [InlineData(500, 500, "ph-r100")]
    [InlineData(0, 300, "ph-r100")]
    [InlineData(300, 0, "ph-r100")]
    [InlineData(-4, -3, "ph-r100")]
    [InlineData(1, 100000, "ph-r40")]
    [InlineData(int.MaxValue, 1, "ph-r300")]
    public void A_tile_gets_the_class_of_its_shape(int width, int height, string shape) =>
        Assert.Contains($"class=\"ph-item {shape}\"", Render(Grid(Tile(width, height))));

    [Theory]
    [InlineData(1, "ph-s3")]        // one 4:3 picture: 1.35, the least a day is wide
    [InlineData(2, "ph-s6")]        // 2.74
    [InlineData(5, "ph-s14")]       // 6.91
    [InlineData(20, "ph-sfull")]
    public void A_day_is_as_wide_as_its_pictures_and_gaps(int pictures, string width) =>
        Assert.Contains($"class=\"ph-day {width}\"", Render(Grid([.. Enumerable.Range(0, pictures).Select(_ => Tile())])));

    [Fact]
    public void Every_shape_class_the_part_can_write_is_in_the_stylesheet()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "PhotoGrid", "PhotoGrid.css");
        for (var step = 40; step <= 300; step += 5)
            Assert.Contains($".ph-r{step} {{ --r: {step / 100}.{step % 100:00}; }}", css);
        for (var step = 3; step <= 32; step++)
            Assert.Contains($".ph-s{step} {{ --s: {step / 2}{(step % 2 == 0 ? "" : ".5")}; }}", css);
    }

    [Fact]
    public void Texts_are_encoded_and_the_picture_is_lazy_with_its_size_and_no_style()
    {
        var html = Render(new PhotoGrid([new PhotoDay("<i>Day</i>", "\"sub\"", [new PhotoTile("/p/1?a=1&b=2", "/t/1.webp", "A \"<b>\" picture", 640, 480) { Favourite = true, Length = "<0:42>" }])]));
        Assert.Contains("&lt;i&gt;Day&lt;/i&gt;", html);
        Assert.DoesNotContain("<i>", html);
        Assert.DoesNotContain("<b>", html);
        Assert.Contains("alt=\"A &quot;&lt;b&gt;&quot; picture\"", html);
        Assert.Contains("href=\"/p/1?a=1&amp;b=2\"", html);
        Assert.Contains("width=\"640\" height=\"480\" loading=\"lazy\" decoding=\"async\"", html);
        Assert.Contains("&lt;0:42&gt;", html);
        Assert.Contains("ph-fav", html);
        Assert.DoesNotContain("style=", html);
        Assert.DoesNotContain("<input", html);
        Assert.DoesNotContain("b-days", html);
    }

    [Fact]
    public void A_day_without_a_title_has_no_heading_and_a_tile_not_ready_has_no_picture()
    {
        var html = Render(new PhotoGrid([new PhotoDay(null, null, [new PhotoTile("/p/1", "", "Coming", 300, 400) { Ready = false }])]));
        Assert.DoesNotContain("<h2", html);
        Assert.DoesNotContain("<img", html);
        Assert.Contains("class=\"ph-wait\" role=\"img\" aria-label=\"Coming\"", html);
        Assert.Contains("ph-r75", html);
        Assert.Equal("", Render(new PhotoGrid([])));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("//example.com/a")]
    public void An_address_with_another_scheme_is_refused(string address)
    {
        Assert.Throws<ArgumentException>(() => Grid(new PhotoTile(address, "/t.webp", "A", 1, 1)));
        Assert.Throws<ArgumentException>(() => Grid(new PhotoTile("/p", address, "A", 1, 1)));
        Assert.Throws<ArgumentException>(() => new MemoryRow(new MemoryCard(address, "/t.webp", "T", "L")));
        Assert.Throws<ArgumentException>(() => new MemoryRow(new MemoryCard("/m", address, "T", "L")));
        Assert.Throws<ArgumentException>(() => Render(new YearRail([("2026", address)])));
    }

    [Fact]
    public void A_picture_of_another_server_and_a_tile_without_a_text_are_refused()
    {
        Assert.Throws<ArgumentException>(() => Grid(new PhotoTile("/p", "https://example.com/a.jpg", "A", 1, 1)));
        Assert.Throws<ArgumentException>(() => Grid(new PhotoTile("/p", "/a.jpg", " ", 1, 1)));
    }

    [Fact]
    public void Choosing_is_a_plain_form_that_posts_the_values_without_script()
    {
        var html = Render(new PhotoGrid([new PhotoDay("Today", null, [Tile(value: "a\"1"), Tile(), Tile(value: "b2")])])
        {
            Selection = PhotoGrid.Choose("/photos/bulk", "photo", new BulkAction("common.delete", "delete", Ic.Trash)),
        });
        Assert.Contains("<form", html);
        Assert.Contains("method=\"post\"", html);
        Assert.Contains("action=\"/photos/bulk\"", html);
        Assert.Contains("id=\"bulk-photo\"", html);
        Assert.Contains("type=\"checkbox\" name=\"photo\" value=\"a&quot;1\" form=\"bulk-photo\"", html);
        Assert.Contains("type=\"checkbox\" name=\"photo\" value=\"b2\" form=\"bulk-photo\"", html);
        Assert.Equal(2, html.Split("type=\"checkbox\"").Length - 1);      // a tile without a value has no box
        Assert.Contains("type=\"submit\" form=\"bulk-photo\" name=\"do\" value=\"delete\"", html);
        Assert.Contains("<b-days class=\"photo-grid has-select\"", html);
        Assert.Contains("data-select", html);
    }

    [Fact]
    public void The_select_button_can_live_in_the_page_bar()
    {
        var html = Render(new PhotoGrid([new PhotoDay(null, null, [Tile(value: "a")])]) { SelectInBar = true, Selection = PhotoGrid.Choose("/bulk", "photo") });
        Assert.Contains("id=\"photos\"", html);
        Assert.DoesNotContain("day-tools", html);
    }

    [Fact]
    public void The_year_rail_marks_the_current_year_and_the_memory_row_takes_at_most_five()
    {
        var rail = Render(new YearRail([("2026", "/?y=2026"), ("<2025>", "/?y=2025")], "2026"));
        Assert.Contains("href=\"/?y=2026\" aria-current=\"true\">2026</a>", rail);
        Assert.Contains("&lt;2025&gt;", rail);
        var row = Render(new MemoryRow(new MemoryCard("/m/1", "/t.webp", "<t>", "&")));
        Assert.Contains("alt=\"\"", row);
        Assert.Contains("<b>&lt;t&gt;</b>", row);
        var card = new MemoryCard("/m", "/t.webp", "T", "L");
        Assert.Throws<ArgumentException>(() => new MemoryRow(card, card, card, card, card, card));
        Assert.Equal("", Render(new MemoryRow()));
    }
}
