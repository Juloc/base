using Base.Service;
using Base.Ui;
using Xunit;

namespace Base.Tests;

/// <summary>What the program of a window may ask the browser for (decision 966): only what the desktop names, only for the origins it frames.</summary>
public class DeskAsksTests
{
    private static readonly AppEntry Remote = new("r1", "Remote", "/i.svg", "https://remote.example.com/"), Other = new("o1", "Other", "/i.svg", "https://other.example.com/");

    private static DeskFrame Desk(IReadOnlyDictionary<string, string> asks, params string[] frames) => new(DeskState.Empty, [Remote, Other], "/") { Frames = frames, Asks = asks };

    [Fact]
    public void The_microphone_goes_to_a_named_app_that_the_desk_frames_and_to_nobody_else()
    {
        string[] both = ["https://remote.example.com", "https://other.example.com"];
        Assert.Equal(["https://remote.example.com"], Desk(new Dictionary<string, string> { ["r1"] = "microphone autoplay", ["o1"] = "clipboard-read" }, both).MicrophoneOrigins);
        Assert.Empty(Desk(new Dictionary<string, string> { ["r1"] = "microphone" }, "https://other.example.com").MicrophoneOrigins);          // not framed: not named
        Assert.Empty(Desk(new Dictionary<string, string>(), both).MicrophoneOrigins);
        Assert.Equal(["microphone"], DeskAsks.Clean("camera microphone * microphone;"));
    }

    [Fact]
    public void The_policy_names_https_origins_only_and_keeps_everything_else_forbidden()
    {
        Assert.Equal(SecurityHeaders.Permissions, SecurityHeaders.PermissionsFor(false, null));
        Assert.Equal("camera=(), microphone=(self), geolocation=(), payment=(), usb=()", SecurityHeaders.PermissionsFor(true, null));
        Assert.Equal("camera=(), microphone=(self \"https://remote.example.com\"), geolocation=(), payment=(), usb=()",
            SecurityHeaders.PermissionsFor(false, ["https://remote.example.com", "http://remote.example.com", "https://x.example.com/path", "*", "https://a.example.com\"), camera=(*"]));
        Assert.Contains("microphone=(self \"http://localhost:8099\")", SecurityHeaders.PermissionsFor(false, ["http://localhost:8099"]));          // a try on this machine
    }
}
