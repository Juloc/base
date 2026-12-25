using System.Buffers;
using System.Text;
using Base.Ui;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Base.Tests;

/// <summary>Decision 1054: the landing page presses the finish itself, once, and never again after a post.</summary>
public class OutsideFinishTests
{
    private static string Render(FormState? posted)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts([("outside.finishing", "Connecting {name}"), ("outside.finish", "Connect {name}"), ("outside.almost_done", "Almost done")]), "TOK", null, null, null, posted);
        new OutsideFinish("/settings/google").Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void The_finish_is_a_post_with_the_token_that_presses_itself_and_is_one_button_without_script()
    {
        var html = Render(null);
        Assert.Contains("<b-autostart>", html);
        // what the server writes holds while nothing has started (a visit from outside, no script); the other words wait for the script that presses
        Assert.Contains("data-busy=\"Connecting Google\">Almost done</p>", html);
        Assert.Contains("method=\"post\" action=\"/settings/google\"", html);
        Assert.Contains("value=\"TOK\"", html);
        Assert.Contains("name=\"do\" value=\"finish\"", html);
        Assert.Contains("Connect Google", html);
        Assert.Contains("<button", html);
    }

    [Fact]
    public void After_a_post_nothing_starts_by_itself()
    {
        var html = Render(new FormState(new FormData(new FormCollection(new Dictionary<string, StringValues>())), null));
        Assert.DoesNotContain("b-autostart", html);
        Assert.DoesNotContain("Connecting Google", html);
        Assert.DoesNotContain("Almost done", html);
        Assert.Contains("name=\"do\" value=\"finish\"", html);
    }
}
