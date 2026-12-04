using System.Buffers;
using System.Text;
using Base.Ui;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Base.Tests;

/// <summary>The settings form (SHELL-03): its save bar, its question before leaving, and the path a save goes on to. What the browser does with them is walked by the behaviours of the walkthrough.</summary>
public class SettingsFormTests
{
    private static readonly TextSet Words = HtmlWriterTests.Texts(("a", "A"), ("common.save", "Save"), ("common.discard", "Discard"), ("leave.title", "Save changes?"), ("leave.text", "Not saved."),
        ("leave.save", "Save"), ("leave.discard", "Discard"), ("leave.stay", "Stay"));

    private static string Render(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Words, "tok");
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void A_settings_form_has_the_save_bar_and_the_question_and_works_without_script()
    {
        var html = Render(Form.ForSettings("/settings", new FormControl("a", "a", FormState.Empty), new SaveBar()));
        Assert.Matches("""<form class="stack" data-settings method="post" action="/settings">""", html);       // on the form itself, not on its token
        Assert.Contains("class=\"form-actions save-bar\"", html);
        Assert.Contains("data-discard", html);
        // the save button is a plain submit button inside the form: without script the form is sent as ever and the bar is always there
        Assert.Matches("""<button class="btn go" type="submit">.*Save</button>""", html);
        // the question stands after the form, closed (a dialog without the open attribute), with its three buttons
        var after = html[(html.IndexOf("</form>", StringComparison.Ordinal))..];
        Assert.Contains("<dialog class=\"sheet blocking size-s leave\"", after);
        Assert.DoesNotContain(" open", after[..after.IndexOf('>', StringComparison.Ordinal)]);
        foreach (var what in new[] { "stay", "discard", "save" }) Assert.Contains($"data-leave=\"{what}\"", after);
        // a form that is no settings form has neither
        var plain = Render(new Form("/x", new FormControl("a", "a", FormState.Empty)));
        Assert.DoesNotContain("data-settings", plain);
        Assert.DoesNotContain("<dialog", plain);
    }

    private static FormData Post(params (string Name, string Value)[] fields) =>
        new(new FormCollection(fields.ToDictionary(f => f.Name, f => new StringValues(f.Value))));

    [Fact]
    public void The_next_path_after_a_save_is_a_path_of_this_server_and_only_when_asked_for()
    {
        Assert.Equal("/people", LeaveNext.Choose(Post(("leave", "1"), ("next", "/people")), "/settings"));
        Assert.Equal("/a?b=1#c", LeaveNext.Choose(Post(("leave", "1"), ("next", "/a?b=1#c")), "/settings"));
        // without the mark the page's own answer stands (other forms post a `next` of their own and handle it themselves)
        Assert.Equal("/settings", LeaveNext.Choose(Post(("next", "/people")), "/settings"));
        // another server, a path that names one, a backslash, a control character and nothing are never followed
        foreach (var bad in new[] { "https://example.com/", "//example.com", "/\\example.com", "/a\nb", "people", "" })
            Assert.Equal("/settings", LeaveNext.Choose(Post(("leave", "1"), ("next", bad)), "/settings"));
    }
}
