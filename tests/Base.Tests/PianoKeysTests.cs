using Base.Ui;

namespace Base.Tests;

/// <summary>The keyboard (PianoKeys, decision 914): which keys, their states and their names.</summary>
public class PianoKeysTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("pianokeys.label", "Keyboard"), ("pianokeys.sharp", "{name} sharp"), ("score.note.c", "C"), ("score.note.d", "D"), ("score.note.e", "E"), ("score.note.f", "F"),
        ("score.note.g", "G"), ("score.note.a", "A"), ("score.note.b", "H"), ("score.note.bflat", "B")));

    [Fact]
    public void Black_keys_stand_between_the_white_ones_and_none_after_the_last()
    {
        Assert.Equal([60, 61, 62, 63, 64, 65], PianoKeys.Keys("C4", 4));
        Assert.Equal(25, PianoKeys.Keys("C3", 15).Count);
        Assert.Throws<ArgumentException>(() => PianoKeys.Keys("C#4", 3));
    }

    [Fact]
    public void The_states_are_classes_and_the_names_are_the_persons()
    {
        var html = Render(new PianoKeys("C4", 7) { NextRight = [60], NextLeft = [62], Pressed = [64], Wrong = [61], Fingers = new Dictionary<int, int> { [60] = 1 } });
        Assert.Contains("class=\"pk-key pk-w next\" type=\"button\" data-k=\"60\"", html);
        Assert.Contains("class=\"pk-key pk-w next left\" type=\"button\" data-k=\"62\"", html);
        Assert.Contains("class=\"pk-key pk-w down\" type=\"button\" data-k=\"64\"", html);
        Assert.Contains("class=\"pk-key pk-b bad\" type=\"button\" data-k=\"61\" aria-label=\"C sharp\"", html);
        Assert.Contains("aria-label=\"H\"", html);
        Assert.Contains("class=\"pk-finger\">1</span>", html);
        Assert.DoesNotContain("pk-name", Render(new PianoKeys("C4", 7) { Names = false }));
    }

    [Fact]
    public void Every_range_is_written_and_each_key_says_where_it_is_hidden()
    {
        var html = Render(new PianoKeys("C3", 15) { Phone = ("C4", 8), Wide = ("C3", 22) });
        Assert.Equal(PianoKeys.Keys("C3", 22).Count, html.Split("<button").Length - 1);
        Assert.Contains("<div class=\"pk-slot pk-not-s\"><button class=\"pk-key pk-w\" type=\"button\" data-k=\"48\"", html);
        Assert.Contains("<div class=\"pk-slot\"><button class=\"pk-key pk-w\" type=\"button\" data-k=\"60\"", html);
        Assert.Contains("<div class=\"pk-slot pk-not-s pk-not-m\"><button class=\"pk-key pk-w\" type=\"button\" data-k=\"74\"", html);
        // the C sharp after the last white key of a range is hidden in it, its white key is not
        Assert.Contains("class=\"pk-key pk-b pk-not-s pk-not-m\" type=\"button\" data-k=\"73\"", html);
        Assert.Contains("class=\"pk-key pk-b pk-not-s\" type=\"button\" data-k=\"49\"", html);
    }
}
