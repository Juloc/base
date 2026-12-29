using System.Text.RegularExpressions;

namespace Base.Tests;

/// <summary>One rule for "this is a phone" (decision 1144): the scripts of the desk read it from PhoneShell.js, its stylesheets write it out word for word, and none keeps a rule of its own by width alone.</summary>
public class PhoneShellTests
{
    private const string Touch = "(pointer: coarse) and (hover: none) and";
    private const string Phone = $"(max-width: 599px), {Touch} (max-device-width: 599px), {Touch} (max-device-height: 599px)";
    private const string Wide = "(min-width: 600px) and (not ((pointer: coarse) and (hover: none) and ((max-device-width: 599px) or (max-device-height: 599px))))";

    [Theory]
    [InlineData("DeskFrame", "DeskFrame.css")]
    [InlineData("DeskFrame", "DeskFlush.css")]
    [InlineData("DeskFrame", "DeskGroups.css")]
    [InlineData("DeskFrame", "DeskDemo.css")]
    [InlineData("Push", "Push.css")]
    [InlineData("Notify", "Notify.css")]
    [InlineData("Notify", "NoticeKeys.css")]
    [InlineData("InstallAsk", "InstallAsk.css")]
    public void A_stylesheet_of_the_shell_asks_the_one_rule(string folder, string file)
    {
        var css = Repo.Read("src", "Base.Ui", "Components", folder, file);
        foreach (Match media in Regex.Matches(css, @"@media ([^{]+?) \{"))
        {
            var asked = media.Groups[1].Value;
            if (!asked.Contains("599px") && !asked.Contains("600px")) continue;
            Assert.True(asked.Contains(Phone) || asked.Contains(Wide) || asked.Contains($"{Touch} (max-device-height: 599px)"), $"{file}: @media {asked}");
        }
    }

    [Fact]
    public void The_scripts_of_the_shell_read_the_rule_from_one_place()
    {
        var one = Repo.Read("src", "Base.Ui", "Components", "DeskFrame", "PhoneShell.js");
        Assert.Contains("'(pointer: coarse) and (hover: none) and'", one);
        Assert.Contains("`(max-width: 599px), ${TOUCH} (max-device-width: 599px), ${TOUCH} (max-device-height: 599px)`", one);
        foreach (var (folder, file) in new[] { ("DeskFrame", "Desk.js"), ("DeskFrame", "Switch.js"), ("DeskFrame", "Phone.js"), ("DeskFrame", "Anchored.js"), ("InstallAsk", "InstallAsk.js") })
        {
            var script = Repo.Read("src", "Base.Ui", "Components", folder, file);
            Assert.Contains("import { PHONE } from './PhoneShell.js';", script);
            Assert.DoesNotContain("max-width: 599px", script);
        }
    }
}
