using System.Net;

namespace Base.Tests;

/// <summary>Decision 749: an installed app signs in through the hub in a window of its own; the page that ends that window's flow, and the script's limits.</summary>
public class HubWindowTests
{
    [Theory]
    [InlineData("%2Fitems%3Fdone%3D1", "/items?done=1")]
    [InlineData("%2F%2Fevil.example%2Fx", "/")]                  // another host is never a next stop
    [InlineData("https%3A%2F%2Fevil.example%2F", "/")]
    [InlineData("", "/")]
    public async Task The_end_of_the_window_tells_the_app_and_links_on_to_a_path_of_this_server_only(string given, string expected)
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var request = new HttpRequestMessage(HttpMethod.Get, "/sign-in/window?next=" + given);
        request.Headers.Add("Accept", "text/html");
        var response = await kit.Client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var encoded = expected.Replace("&", "&amp;");
        Assert.Contains($"<b-hubdone data-next=\"{encoded}\"></b-hubdone>", html);
        Assert.Contains($"href=\"{encoded}\"", html);
        Assert.Contains("c/HubWindow.js", html);
        Assert.DoesNotContain("evil.example", html);
    }

    [Fact]
    public void The_script_opens_a_window_only_in_an_installed_app_on_a_press_and_goes_on_to_a_path_of_this_server()
    {
        var js = Repo.Read("src", "Base.Ui", "Components", "HubWindow", "HubWindow.js");
        Assert.Contains("window.top === window", js);                                   // never in a frame of a desk
        Assert.Contains("(display-mode: ${m})", js);
        Assert.Contains("if (!installed()) return;", js);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(js, @"window\.open\("));
        Assert.True(js.IndexOf("window.open(", StringComparison.Ordinal) > js.IndexOf("addEventListener('submit'", StringComparison.Ordinal), "a window opens only from the person's press");
        Assert.Contains("!p.startsWith('//')", js);                                     // the next stop is a path of this server
        // where the hub is the only way, an installed app waits for the press: a window opened without one is blocked
        Assert.Contains("this.querySelector('b-hubwindow')", Repo.Read("src", "Base.Ui", "Components", "AutoStart", "AutoStart.js"));
    }
}
