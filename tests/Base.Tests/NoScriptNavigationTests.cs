using System.Text.RegularExpressions;

namespace Base.Tests;

/// <summary>No script changes a page on navigation (UI-32, decision 1091): only the modules named here may both change the address and fetch a page or a part of one. The one that changes pages is <c>SoftNav.js</c>, for the frame with a bar that plays on.</summary>
public class NoScriptNavigationTests
{
    private static readonly string[] Named =
    [
        "kit.js",             // asks /api/health once after hours away; its replaceState takes the desk's mark out of the address (decisions 509, 1146)
        "Desk.js",            // the desktop shell: its windows and the saved layout, no page of the app
        "DialogHost.js",      // a window over the page
        "Endless.js",         // rows added while scrolling
        "MediaView.js",       // takes its own parameter out of the address and posts one number, no page
        "Pager.js",           // rows added while scrolling; a jump loads the page
        "SoftNav.js",         // the bar that plays on
        "SumBar.js",          // running numbers
        "Swap.js",            // a tick or a star posted from a list
    ];

    private static IEnumerable<string> Modules() => Directory.EnumerateFiles(Repo.Path_("src"), "*.js", SearchOption.AllDirectories)
        .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    [Fact]
    public void Only_the_named_modules_change_the_address_and_fetch_a_page()
    {
        var both = Modules().Where(f => File.ReadAllText(f) is var js && Regex.IsMatch(js, @"history\.(pushState|replaceState)\(") && Regex.IsMatch(js, @"\b(fetch|askPart|askPage)\(")).Select(Path.GetFileName).ToList();
        Assert.Empty(both.Except(Named));
    }

    [Fact]
    public void Only_the_frame_bar_switches_the_soft_page_change_on()
    {
        var writers = Directory.EnumerateFiles(Repo.Path_("src"), "*.cs", SearchOption.AllDirectories).Where(f => File.ReadAllText(f) is var cs && (cs.Contains("c/SoftNav.js") || cs.Contains("Tag.BSoftNav"))).Select(Path.GetFileName).ToList();
        Assert.Equal(["Shell.cs"], writers);
        Assert.Single(Regex.Matches(Repo.Read("src", "Base.Ui", "Shell.cs"), "c/SoftNav\\.js"));
    }

    [Fact]
    public void The_view_without_an_end_takes_no_press_a_link_of_the_calendar_loads_its_page()
    {
        var js = Repo.Read("src", "Base.Ui", "Components", "Endless", "Endless.js");
        Assert.DoesNotContain("addEventListener('click'", js);
    }
}
