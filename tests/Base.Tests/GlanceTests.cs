using Base.Ui;

namespace Base.Tests;

/// <summary>The glance parts of the phone's home (decision 852): the pure choices, which appointment is next, what a card lists and what it leaves to "+n more".</summary>
public class GlanceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private static AgendaEvent At(string title, int hours, string? place = null) => new(title, Now.AddHours(hours), Now.AddHours(hours).ToString("HH:mm"), place);

    [Fact]
    public void The_next_appointment_is_the_earliest_one_that_has_not_started_whatever_the_order_given()
    {
        var next = GlanceText.Next([At("late", 6), At("past", -2), At("soon", 2), At("later", 3)], Now);
        Assert.Equal("soon", next?.Title);
    }

    [Fact]
    public void An_appointment_that_starts_now_is_next_and_none_ahead_is_none()
    {
        Assert.Equal("now", GlanceText.Next([At("earlier", -1), At("now", 0)], Now)?.Title);
        Assert.Null(GlanceText.Next([At("a", -3), At("b", -1)], Now));
        Assert.Null(GlanceText.Next([], Now));
    }

    [Fact]
    public void The_second_line_is_the_time_and_the_place_when_there_is_one()
    {
        Assert.Equal("14:00 \u00b7 Park Clinic", GlanceText.Detail(At("x", 2, "Park Clinic")));
        Assert.Equal("14:00", GlanceText.Detail(At("x", 2)));
        Assert.Equal("14:00", GlanceText.Detail(At("x", 2, "  ")));
    }

    [Fact]
    public void Only_the_open_tasks_are_listed_in_their_order_and_the_rest_is_what_does_not_fit()
    {
        var open = GlanceText.Open([new("a"), new("b", true), new("c"), new("d"), new("e")]);
        Assert.Equal(["a", "c", "d", "e"], open.Select(t => t.Text));
        Assert.Equal(1, GlanceText.Rest(open.Count, GlanceText.TasksShown));
        Assert.Equal(0, GlanceText.Rest(2, GlanceText.TasksShown));
        Assert.Equal(0, GlanceText.Rest(0, GlanceText.EventsShown));
    }

    [Theory]
    [InlineData(0, "gl-c0")]
    [InlineData(9, "gl-c9")]
    [InlineData(10, "gl-c0")]
    [InlineData(-1, "gl-c9")]
    public void A_colour_number_maps_into_the_ten_category_colours(int colour, string expected) => Assert.Equal(expected, GlanceText.ColourClass(colour));
}
