using System.Text.RegularExpressions;

namespace Base.Tests;

/// <summary>Touch targets (MOBILE-01). The contrast checks of the colour tokens were removed on the owner's word, see decision 70.</summary>
public class ContrastTests
{
    [Fact]
    public void The_touch_target_is_at_least_44_px()
    {
        var css = Repo.Read("src", "Base.Ui", "Kit", "tokens.css");
        var touch = Regex.Match(css, @"--touch:\s*(\d+)px");
        Assert.True(touch.Success && int.Parse(touch.Groups[1].Value) >= 44, "--touch must be at least 44px");
        Assert.Matches(@"--control-h:\s*var\(--touch\)", css);
        // the compact height applies only on a wide screen that is not driven by a finger
        var compact = Regex.Matches(css, @"@media\s*([^{]+)\{\s*:root\s*\{\s*--control-h:");
        Assert.Single(compact);
        Assert.Contains("not (pointer: coarse)", compact[0].Groups[1].Value);
        // and in the styles nothing a finger presses is given a smaller fixed height
        var styles = Repo.KitCss();
        // the Family Design button is 52 px high (bigger than 44, so MOBILE-01 holds), a place of the pill 46 px with the pill's own padding around it
        Assert.Matches(@"\.btn \{[^}]*height:\s*52px", styles);
        var dock = Repo.Read("src", "Base.Ui", "Components", "Dock", "Dock.css");      // the bar's rules are in its own file (decision 862)
        Assert.Matches(@"\.pill \.tab \{[^}]*height:\s*(46|52)px", dock); Assert.Matches(@"\.pill > a \{[^}]*height:\s*46px", dock);
        Assert.Matches(@"\.switch\s*\{[^}]*min-height:\s*var\(--touch\)", styles);
    }
}
