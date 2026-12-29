using System.Text.Json.Nodes;
using Base.Web;
using Base.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

public partial class SoftNavBrowserTests
{
    /// <summary>
    /// "Set once at the hub, valid everywhere" (decision 1138) in a real browser: a program stands in a window of a desk at another origin, the hub's settings event changes the language, the desk says "look", and the open page
    /// is there again in the new language without a press. With something typed it stays.
    /// </summary>
    [Fact]
    public async Task An_open_window_of_the_desk_takes_the_language_the_hub_changed()
    {
        await using var page = await Page.OpenAsync(options: o => o with { Embeddable = true });
        await page.WindowTakesTheLanguageAsync();
    }

    private sealed partial class Page
    {
        public async Task WindowTakesTheLanguageAsync()
        {
            await using var hub = await TestHub.StartAsync();
            var services = _kit.App.Services;
            await services.GetRequiredService<HubSettingsStore>().SaveAsync(hub.Url, TestHub.ClientId, TestHub.Secret, true, Ct);
            await _db.ExecAsync("update users set hub_sub = 'sub-anna'");
            await _db.ExecAsync("delete from user_settings");
            using var server = new HttpClient();
            async Task Hubs(string locale)
            {
                var token = hub.SettingsToken("sub-anna", new() { ["locale"] = locale });
                var answer = await server.PostAsync(_kit.Origin + HubPaths.BackChannelLogout, new FormUrlEncodedContent([new KeyValuePair<string, string>("settings_token", token)]), Ct);
                Assert.True(answer.IsSuccessStatusCode, answer.StatusCode.ToString());
            }

            await Hubs("en");
            await SendAsync("Page.navigate", new JsonObject { ["url"] = hub.Url + "/desk?app=" + Uri.EscapeDataString(_kit.Origin + "/account") });
            await UntilFrameAsync("document.readyState === 'complete' && document.documentElement.lang === 'en' && document.querySelector('meta[name=base-desk]')");
            var say = $"document.querySelector('iframe').contentWindow.postMessage({{ t: 'base.desk.look' }}, '{_kit.Origin}')";

            await Hubs("de");
            await RunAsync(say);
            await UntilFrameAsync("document.readyState === 'complete' && document.documentElement.lang === 'de'");

            // something typed is not thrown away: the page stays as it is
            await InFrameAsync("(() => { const i = document.createElement('input'); i.id = 'typed'; document.body.append(i); i.value = 'half a sentence'; })()");
            await Hubs("en");
            await RunAsync(say);
            await Task.Delay(5000, Ct);
            await UntilFrameAsync("document.documentElement.lang === 'de' && document.getElementById('typed').value === 'half a sentence'");
            Assert.Empty(_script);
        }

        // the program's page is of another origin than the desk: it is asked in a world of its own, made anew after every load
        private async Task<JsonNode?> InFrameAsync(string expression)
        {
            var tree = await SendAsync("Page.getFrameTree");
            if (tree["frameTree"]!["childFrames"]?.AsArray().FirstOrDefault() is not { } child) return null;
            var world = await SendAsync("Page.createIsolatedWorld", new JsonObject { ["frameId"] = (string)child["frame"]!["id"]! }, leaving: true);
            if (world["executionContextId"] is not { } context) return null;
            var answer = await SendAsync("Runtime.evaluate", new JsonObject { ["expression"] = expression, ["contextId"] = (int)context, ["returnByValue"] = true }, leaving: true);
            return answer["result"]?["value"];
        }

        private async Task UntilFrameAsync(string condition)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (await InFrameAsync($"(() => {{ try {{ return !!({condition}); }} catch {{ return false; }} }})()") is not { } value || !(bool)value)
            {
                if (watch.Elapsed > TimeSpan.FromSeconds(40)) Assert.Fail("waited 40 s in the window for: " + condition + "\n" + await InFrameAsync("location.href + ' ' + document.documentElement.outerHTML.slice(0, 400)") + "\n" + string.Join('\n', _errors));
                await Task.Delay(200, Ct);
            }
        }
    }
}
