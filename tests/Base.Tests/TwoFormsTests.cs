using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>A page of several forms: the post that is answered names its form (the hidden <c>_form</c> of a <see cref="Form"/> with an id), the others keep their own starting values and the error stands in the form that was sent.</summary>
public class TwoFormsTests
{
    private static readonly TextSet Words = HtmlWriterTests.Texts(("a", "A"), ("b", "B"), ("c", "C"), ("go", "Save"), ("err.name_taken", "That name is taken."), ("form.error.required", "Required"));

    private static string Render(FormState state)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Words, "tok", posted: state);
        new Form("/one", new FormControl("a", "a", state, start: "start-a"), new FormCheck("c", "c", state, start: true), new Button("go")) { Id = "one" }.Write(ref h);
        new Form("/two", new FormControl("b", "b", state, start: "start-b"), new Button("go")) { Id = "two" }.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void The_form_that_was_posted_shows_what_was_entered_and_the_other_keeps_its_own_values()
    {
        var state = FormState.Failed(new Dictionary<string, string> { ["_form"] = "two", ["b"] = "typed-b" }, new Dictionary<string, string> { ["b"] = "required" });
        var html = Render(state);
        Assert.Contains("value=\"typed-b\"", html);
        Assert.Contains("value=\"start-a\"", html);
        Assert.Contains("checked", html);                       // the check box of the other form keeps its start
        Assert.DoesNotContain("start-b", html);

        var first = Render(FormState.Failed(new Dictionary<string, string> { ["_form"] = "one", ["a"] = "typed-a" }, new Dictionary<string, string>()));
        Assert.Contains("value=\"typed-a\"", first);
        Assert.Contains("value=\"start-b\"", first);
        Assert.DoesNotContain("checked", first);                // unticked in the form that was sent
        Assert.Equal("start-b", FormState.Failed(new Dictionary<string, string> { ["_form"] = "one" }, new Dictionary<string, string>()).Value("b", "start-b"));
    }

    [Fact]
    public void Without_ids_the_page_behaves_as_before()
    {
        var state = FormState.Failed(new Dictionary<string, string> { ["a"] = "typed-a" }, new Dictionary<string, string>());
        Assert.Equal("", state.Value("b", "start-b"));
    }
}
