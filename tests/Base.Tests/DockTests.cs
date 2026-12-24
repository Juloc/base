namespace Base.Tests;

/// <summary>The phone's bar of places (decision 1028): the stylesheet sizes the places, the script only brings the chosen one into sight.</summary>
public class DockTests
{
    [Fact]
    public void The_stylesheet_sizes_the_places_of_the_phones_bar_and_the_script_writes_no_width()
    {
        var css = Repo.Read("src", "Base.Ui", "Components", "Dock", "Dock.css");
        Assert.Matches(@"\.tab:nth-child\(6\)\) > \.tab \{ flex: 0 0 calc\(\(100vw - 40px\) / 4\.5\)", css);      // from six places four and a half are in sight
        var script = Repo.Read("src", "Base.Ui", "Components", "Dock", "Dock.js");
        Assert.DoesNotContain(".style.", script);
        Assert.Contains("scrollLeft", script);
    }
}
