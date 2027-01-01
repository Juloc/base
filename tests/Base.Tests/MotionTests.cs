using System.Text.RegularExpressions;

namespace Base.Tests;

/// <summary>
/// Nothing moves by itself when a page loads or content arrives (owner, 21 Dec): motion answers an action (a menu or dialog opens, a button is pressed, a box is ticked) or shows that something is loading.
/// A keyframe animation of a part CSS file must be one of the keyframes below, each with its reason; <c>@starting-style</c> (an entry animation on arrival) is not used at all.
/// </summary>
public partial class MotionTests
{
    /// <summary>The allowed keyframes and why. A new one needs a reason here and a person's action or a loading state behind it.</summary>
    internal static readonly Dictionary<string, string> Allowed = new()
    {
        ["going"] = "the bar at the top while the next page loads, in a frame or an installed app (a loading state, decision 1176)",
        ["going-in"] = "the same bar under reduced motion: it fades in and stands still",
        ["spin"] = "a spinner: something is loading or a button is busy",
        ["shimmer"] = "the skeleton while content loads",
        ["act-rot"] = "the ring of a running job whose length is not known turns (Material circular indeterminate: a loading state)",
        ["act-dash"] = "the arc of that ring grows and its tail catches up (the same loading state)",
        ["ab-p"] = "the bar of a running job whose length is not known: first segment (Material linear indeterminate: a loading state)",
        ["ab-ps"] = "the same bar: the first segment's length",
        ["ab-s"] = "the same bar: second segment",
        ["ab-ss"] = "the same bar: the second segment's length",
        ["pulse"] = "the dot of a terminal that waits for its connection (a loading state)",
        ["sheet-fade-t"] = "scroll-driven: the body of a dialog fades at the head as the person scrolls it (nothing runs by itself)",
        ["sheet-fade-b"] = "scroll-driven: the same at the foot, until the person has scrolled to the end",
        ["sheet-under"] = "scroll-driven: what passes under the foot of a dialog page on a phone fades until the end of the page",
        ["sheet-in"] = "a sheet, a dropdown list, a menu or the selection bar opens (an action)",
        ["fade-in"] = "the scrim and the popover behind an opened sheet or dialog (an action)",
        ["window-in"] = "a dialog or a menu opens (an action)",
        ["win-in"] = "a window of the desk opens (an action)",
        ["toast-down"] = "a toast arrives after an action",
        ["hint-away"] = "the toast of a hint leaves again by itself",
        ["toast-rest"] = "the ring round the sign of such a toast: the time left before it leaves",
        ["tick-pop"] = "a box or a done circle is ticked (an action)",
        ["fade-l"] = "scroll-driven: the phone bar row gets its soft edge at the left as the person swipes it (nothing runs by itself)",
        ["fade-r"] = "scroll-driven: the phone bar row has its soft edge at the right until the person has swiped to the end",
        ["row-end-back"] = "scroll-driven: the key at the start of a row is there only while the row is scrolled on (nothing runs by itself)",
        ["row-end-on"] = "scroll-driven: the key at its end, until the person has scrolled to the end",
        ["row-fade-l"] = "scroll-driven: the soft edge under that key at the start",
        ["row-fade-r"] = "scroll-driven: the soft edge under that key at the end",
        ["hero-fill"] = "the hero carousel: the current dot fills while the slide waits (owner: the carousel stays)",
        ["hero-fill-b"] = "the same fill under a second name, so the script can restart it",
        ["media-spin"] = "the loading mark of a media availability tag: it turns while the title is searched (a loading state)",
        ["media-bob"] = "the loading mark of a media availability tag: the arrow of a download bobs (a loading state)",
        ["media-fade"] = "a picture that came late fades in over its calm ground (a loading state; one that is there already does not)",
        ["t-pin-left"] = "scroll-driven: a table with pinned columns gets its left edge as the person scrolls it sideways (nothing runs by itself)",
        ["t-pin-right"] = "scroll-driven: the right edge of that table goes when the person has scrolled to the end",
        ["list-bar-stuck"] = "scroll-driven: the bar gets its edge as the person scrolls",
        ["x-in"] = "a menu of the bar of a session opens (an action)",
        ["chat-dot"] = "the three dots of an answer that has not said anything new yet (a loading state; still under reduced motion)",
        ["ph-wiggle"] = "the keys of a phone's session wiggle while the person changes the row, after a long press, until Done (the approved drawing of 23 Dec)",
    };

    /// <summary>Keyframes that may run for ever: a spinner, a waiting dot, or keys the person is just rearranging.</summary>
    private static readonly HashSet<string> MayRepeat = ["spin", "shimmer", "act-rot", "act-dash", "ab-p", "ab-ps", "ab-s", "ab-ss", "pulse", "media-spin", "media-bob", "chat-dot", "ph-wiggle"];

    [GeneratedRegex(@"@keyframes\s+([\w-]+)")]
    private static partial Regex Keyframes();

    [GeneratedRegex(@"(?<![\w-])animation(?:-name)?\s*:\s*([^;}]*)")]
    private static partial Regex Animation();

    private static string AllParts()
    {
        var parts = Repo.StyleSources();
        return Regex.Replace(string.Join("\n", parts.Select(p => Repo.Read(["src", "Base.Ui", .. p.Split('/')]))), @"/\*.*?\*/", "", RegexOptions.Singleline);
    }

    [Fact]
    public void Only_the_listed_keyframes_exist_and_every_listed_one_is_used()
    {
        var css = AllParts();
        var defined = Keyframes().Matches(css).Select(m => m.Groups[1].Value).ToHashSet();
        Assert.True(defined.IsSubsetOf(Allowed.Keys), "a keyframe that is not in MotionTests.Allowed (with its reason): " + string.Join(", ", defined.Except(Allowed.Keys)));
        Assert.True(Allowed.Keys.ToHashSet().IsSubsetOf(defined), "listed but not defined any more: " + string.Join(", ", Allowed.Keys.Except(defined)));
    }

    [Fact]
    public void An_animation_names_an_allowed_keyframe_and_only_a_spinner_repeats()
    {
        var problems = new List<string>();
        foreach (Match m in Animation().Matches(AllParts()))
        {
            var v = m.Groups[1].Value.Trim();
            if (v is "none" or "inherit" or "initial") continue;
            var names = Regex.Matches(v, @"[a-z][a-z-]*").Select(x => x.Value).Where(Allowed.ContainsKey).ToList();
            if (names.Count == 0) problems.Add("no allowed keyframe in: animation: " + v);
            if (v.Contains("infinite") && !names.Any(MayRepeat.Contains)) problems.Add("repeats for ever: animation: " + v);
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void Nothing_animates_on_arrival_with_starting_style()
    {
        Assert.DoesNotContain("@starting-style", AllParts());
    }
}
