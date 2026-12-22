using System.Buffers;
using System.Net;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The form that computes along (decision 937): its markup, and the post through the guard of every page. That an older answer never overwrites a newer one is in <c>js/swap-plan.test.mjs</c> (<see cref="SwapTests"/>).</summary>
public class LiveFormTests
{
    [Fact]
    public void It_is_a_post_form_with_the_token_beside_the_named_result_and_a_button_for_no_script()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var uses = new PageUses();
        var h = new Html(buffer, HtmlWriterTests.Texts([("form.calculate", "Calculate")]), "tok", null, uses);
        new LiveForm("/pay", [new Text("R")], new Text("F")).Write(ref h);
        var html = Encoding.UTF8.GetString(buffer.WrittenSpan);
        Assert.StartsWith("<b-swap data-parts=\"result\" data-live><div class=\"live-form\"><div class=\"live-grid\"><div class=\"live-result\" aria-live=\"polite\"><div class=\"swap-part\" data-swap=\"result\">R</div></div><form class=\"live-fields\" method=\"post\" action=\"/pay\">", html);
        Assert.Contains("name=\"_token\" value=\"tok\"", html);
        Assert.Contains("<div class=\"live-go\"><button", html);
        Assert.Contains("Calculate", html);
        Assert.EndsWith("</form></div></div></b-swap>", html);
        Assert.Equal(["c/Swap.js"], uses.Files);
    }

    [Fact]
    public async Task The_post_computes_without_the_value_in_an_address_and_is_refused_without_the_token_or_the_permission()
    {
        await using var db = await TestDb.CreateAsync();
        await using var kit = await StartAppKit.StartAsync(db, options: o => o with { PartAssemblies = [typeof(Base.PartsFixtureA.PartAPage).Assembly] });
        var member = await kit.AddPersonAsync("Test Person", "member", "en");
        var viewer = await kit.AddPersonAsync("Test Viewer", "viewer", "en");

        var (done, html) = await kit.SendFormAsync("/part-live", member, ("a", "2"), ("b", "3"));
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        Assert.Contains("<p>sum 5</p>", html);
        Assert.Equal("no-store", done.Headers.CacheControl!.ToString());
        Assert.Null(done.Headers.Location);

        var (wrong, wrongHtml) = await kit.SendFormAsync("/part-live", member, ("a", "x"), ("b", "3"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, wrong.StatusCode);
        Assert.Contains("field-error", wrongHtml);
        Assert.Contains("value=\"x\"", wrongHtml);
        Assert.Equal("no-store", wrong.Headers.CacheControl!.ToString());

        var ct = TestContext.Current.CancellationToken;
        var noToken = await kit.Client.SendAsync(kit.Post("/part-live", member, null, [new("a", "2"), new("b", "3")]), ct);
        Assert.Equal(HttpStatusCode.Forbidden, noToken.StatusCode);
        Assert.DoesNotContain("sum 5", await noToken.Content.ReadAsStringAsync(ct));

        var (denied, deniedHtml) = await kit.SendFormAsync("/part-live", viewer, ("a", "2"), ("b", "3"));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.DoesNotContain("sum 5", deniedHtml);
    }
}
