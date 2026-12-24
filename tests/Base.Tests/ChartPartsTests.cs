using Base.Ui;

namespace Base.Tests;

/// <summary>The width and the scale of columns (decision 1012).</summary>
public class ChartPartsTests
{
    [Theory]
    [InlineData(10, 8)]
    [InlineData(48, 25.92)]
    [InlineData(400, 56)]
    public void A_column_is_as_wide_as_its_place_within_two_bounds(double slot, double width) => Assert.Equal(width, ChartMath.ColumnWidth(slot), 6);

    [Fact]
    public void The_stylesheet_has_the_same_numbers()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "Chart", "ChartForms.css");
        Assert.Contains($"clamp({ChartMath.ColumnMin}px, {ChartMath.ColumnShare * 100}%, {ChartMath.ColumnMax}px)", css);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(19)]
    [InlineData(22)]
    [InlineData(101)]
    [InlineData(0.7)]
    [InlineData(1_000_000)]
    public void The_scale_ends_just_above_the_highest_value_and_its_guides_are_round(double value)
    {
        var top = ChartMath.ColumnTop(value);
        Assert.InRange((top - value) / top, 0.01, 0.15);
        var guides = ChartMath.ColumnGuides(top, value >= 1 && value % 1 == 0);
        Assert.InRange(guides.Length, 1, 5);
        Assert.All(guides, g => Assert.InRange(g, double.Epsilon, top));
        if (value >= 1) Assert.All(guides, g => Assert.Equal(Math.Round(g), g, 6));
    }

    [Fact]
    public void A_chart_of_nothing_has_the_scale_to_four()
    {
        Assert.Equal(4, ChartMath.ColumnTop(0));
        Assert.Equal([1, 2, 3, 4], ChartMath.ColumnGuides(4, true));
    }
}
