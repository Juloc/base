using Base.Ui;

namespace Base.Tests;

/// <summary>Where a long list with page numbers is: page and size from the address are bounded (a page of 0 or beyond the end, a size that is not offered), the range of rows and the page of a row.</summary>
public sealed class ListPlaceTests
{
    [Theory]
    [InlineData("25", 25)]
    [InlineData("100", 100)]
    [InlineData("0", 50)]
    [InlineData("26", 50)]
    [InlineData("1000000", 50)]
    [InlineData("-25", 50)]
    [InlineData("25.0", 50)]
    [InlineData(" 25", 50)]
    [InlineData("99999999999999999999", 50)]
    [InlineData(null, 50)]
    public void A_size_that_is_not_offered_is_the_default(string? text, int size) => Assert.Equal(size, ListPlace.SizeOf(text));

    [Theory]
    [InlineData(null, 1)]
    [InlineData("", 1)]
    [InlineData("0", 1)]
    [InlineData("-3", 1)]
    [InlineData("abc", 1)]
    [InlineData("3", 3)]
    [InlineData("28", 28)]
    [InlineData("29", 28)]
    [InlineData("99999999999999999999999", 28)]
    public void A_page_stays_between_the_first_and_the_last(string? text, int page) => Assert.Equal(page, ListPlace.PageOf(text, 1384, 50));

    [Fact]
    public void The_range_and_the_page_of_a_row()
    {
        var last = ListPlace.At("list", 28, 50, 1384, "/list");
        Assert.Equal((28, 1351L, 1384L, 1350L), (last.Pages, last.From, last.To, last.Skip));
        var empty = ListPlace.At("list", 9, 50, 0, "/list");
        Assert.Equal((1, 1, 0L, 0L), (empty.Page, empty.Pages, empty.From, empty.To));
        Assert.Equal(1, ListPlace.PageOfRow(0, 50));
        Assert.Equal(1, ListPlace.PageOfRow(49, 50));
        Assert.Equal(2, ListPlace.PageOfRow(50, 50));
        Assert.Equal(1, ListPlace.PageOfRow(-1, 50));
        Assert.Equal(50, ListPlace.At("list", 1, 7, 10, "/list").Size);
        Assert.Throws<ArgumentException>(() => ListPlace.At("A list", 1, 50, 10, "/list"));
    }

    [Fact]
    public void The_address_of_another_page_keeps_the_search_and_drops_page_and_size()
    {
        Assert.Equal("/list?q=a&sort=x", ListPlace.Without("/list?q=a&page=3&sort=x&size=25", "page", "size"));
        Assert.Equal("/list", ListPlace.Without("/list?page=3", "page", "size"));
        var place = ListPlace.At("list", 3, 50, 500, "/list?q=a");
        Assert.Equal("/list?q=a&page=4", place.Href(4));
        Assert.Equal("/list?q=a", place.Href(1));
    }

    [Fact]
    public void A_total_that_is_not_known_yet_bounds_nothing_but_the_first_page()
    {
        // a page reads with a huge total first and counts after: the page asked for must stand
        Assert.Equal(3, ListPlace.PageOf("3", long.MaxValue, 50));
        Assert.Equal(100, ListPlace.At("list", 3, 50, long.MaxValue, "/list").Skip);
    }
}
