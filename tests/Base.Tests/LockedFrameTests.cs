using System.Text;
using Base.Service;
using Base.Ui;
using Base.Web.Files;
using Microsoft.AspNetCore.Http;

namespace Base.Tests;

/// <summary>
/// The locked frame (decision 869, SEC-02): HTML that is not ours is shown in a sandboxed frame and sent with a policy that never lacks, whatever the HTML holds; the frame never gets scripts or its own origin; the plain-text variant
/// is text, and only web addresses become links.
/// </summary>
public class LockedFrameTests
{
    private const string PolicyWithoutImages = "sandbox allow-popups allow-popups-to-escape-sandbox; default-src 'none'; style-src 'unsafe-inline'; img-src data: cid:; font-src data:; form-action 'none'; frame-ancestors 'self'; base-uri 'none'";
    private const string PolicyWithImages = "sandbox allow-popups allow-popups-to-escape-sandbox; default-src 'none'; style-src 'unsafe-inline'; img-src data: cid: https:; font-src data:; form-action 'none'; frame-ancestors 'self'; base-uri 'none'";

    /// <summary>A mail that tries everything: script, form, frame, handler, a fake head in a comment, a base with an address.</summary>
    private const string Hostile = "<!-- <head> --><base href=\"https://example.com/\"><script>alert(1)</script><form action=\"https://example.com/x\"><input name=a></form><iframe src=\"https://example.com/\"></iframe><img src=x onerror=alert(1)>";

    private static async Task<(HttpContext Ctx, string Body)> SendAsync(string? html, bool images, string method = "GET")
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = method;
        ctx.Response.Body = new MemoryStream();
        // what the middleware has already written for every answer: the answer must overwrite it
        ctx.Response.Headers.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'";
        ctx.Response.Headers["X-Frame-Options"] = "DENY";
        await LockedHtml.Answer(html, images).ExecuteAsync(ctx);
        ctx.Response.Body.Position = 0;
        return (ctx, Encoding.UTF8.GetString(((MemoryStream)ctx.Response.Body).ToArray()));
    }

    [Theory]
    [InlineData(false, PolicyWithoutImages)]
    [InlineData(true, PolicyWithImages)]
    public async Task The_headers_are_exactly_these_with_and_without_outside_images(bool images, string policy)
    {
        var (ctx, _) = await SendAsync("<p>hello</p>", images);
        var h = ctx.Response.Headers;
        Assert.Equal(policy, h.ContentSecurityPolicy.Single());
        Assert.Equal("nosniff", h["X-Content-Type-Options"].Single());
        Assert.Equal("no-referrer", h["Referrer-Policy"].Single());
        Assert.Equal("private, no-store", h.CacheControl.Single());
        Assert.Equal("SAMEORIGIN", h["X-Frame-Options"].Single());
        Assert.Equal("text/html; charset=utf-8", ctx.Response.ContentType);
        Assert.Equal(StatusCodes.Status200OK, ctx.Response.StatusCode);
    }

    [Fact]
    public void Only_the_pictures_differ_and_https_is_in_img_src_only_when_asked()
    {
        Assert.Equal(PolicyWithoutImages, LockedHtml.Policy(false));
        Assert.Equal(PolicyWithImages, LockedHtml.Policy(true));
        Assert.DoesNotContain("https:", LockedHtml.Policy(false));
        Assert.DoesNotContain("script-src", LockedHtml.Policy(true));
        Assert.DoesNotContain("allow-scripts", LockedHtml.Policy(true));
        Assert.DoesNotContain("allow-same-origin", LockedHtml.Policy(true));
        Assert.DoesNotContain("allow-forms", LockedHtml.Policy(true));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<p>plain</p>")]
    [InlineData("<!DOCTYPE html><html lang=\"de\"><head><title>x</title></head><body>hi</body></html>")]
    [InlineData("<html><body>no head</body></html>")]
    [InlineData("<!-- <head> --><p>a fake head in a comment</p>")]
    [InlineData(Hostile)]
    public async Task The_base_target_and_the_referrer_come_first_and_a_hostile_mail_still_has_the_policy(string html)
    {
        var (ctx, body) = await SendAsync(html, images: false);
        Assert.Equal(PolicyWithoutImages, ctx.Response.Headers.ContentSecurityPolicy.Single());          // the response never lacks it
        Assert.Equal("SAMEORIGIN", ctx.Response.Headers["X-Frame-Options"].Single());
        var head = "<base target=\"_blank\"><meta name=\"referrer\" content=\"no-referrer\">";
        var doctype = System.Text.RegularExpressions.Regex.Match(body, @"\A<!doctype[^>]*>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Assert.StartsWith(head, body[doctype.Length..]);                                                   // first of the document (after a doctype), so a comment cannot hide it
        var look = LockedHtml.Look(allowOutsideImages: false);
        Assert.StartsWith(look, body[(doctype.Length + head.Length)..]);                                   // then the base's own small look, nothing between them
        Assert.Equal(html, body[(doctype.Length + head.Length + look.Length)..^LockedHtml.Tail.Length].Insert(0, body[..doctype.Length]));          // nothing else of the mail was changed
        Assert.EndsWith(LockedHtml.Tail, body);
    }

    [Theory]
    [InlineData("<meta http-equiv=\"refresh\" content=\"0;url=https://example.com/t\">")]
    [InlineData("<META HTTP-EQUIV=refresh CONTENT='0; URL=https://example.com/t'>")]
    [InlineData("<META/http-equiv=refresh content=0;url=https://example.com/t>")]
    [InlineData("<meta\nhttp-equiv=\"refresh\"\ncontent=\"0;url=https://example.com/?a>b\">")]
    [InlineData("<meta http-equiv=refresh content='0;url=https://example.com/?a>b'/>")]
    [InlineData("<meta name=\"referrer\" content=\"unsafe-url\">")]
    [InlineData("<link rel=\"dns-prefetch\" href=\"//example.com\">")]
    [InlineData("<LINK/rel=preconnect href=\"https://example.com\">")]
    [InlineData("<link rel='prefetch' href='https://example.com/?x=>'>")]
    [InlineData("<meta charset=utf-8>")]
    [InlineData("<meta>")]
    [InlineData("<me<meta x>ta http-equiv=refresh content=\"0;url=https://example.com/t\">")]       // the removal must not put a new one together
    [InlineData("<meta<meta x>http-equiv=refresh content=\"0;url=https://example.com/t\">")]
    [InlineData("<meta http-equiv=refresh content=\"0;url=https://example.com/t")]                  // never closed
    public async Task A_meta_or_link_tag_of_the_mail_is_gone_and_our_own_meta_stays_first(string tag)
    {
        var (_, body) = await SendAsync("<!doctype html><html><head><title>x</title>" + tag + "</head><body>text<p>after</p></body></html>", images: true);
        var ours = "<base target=\"_blank\"><meta name=\"referrer\" content=\"no-referrer\">";
        Assert.StartsWith("<!doctype html>" + ours, body);
        var rest = body[("<!doctype html>" + ours).Length..];
        Assert.DoesNotMatch(@"(?i)<(meta|link)[\s/>]", rest);                       // no start tag of either is left anywhere
        Assert.Contains("<title>x</title>", rest);
        Assert.Contains("<p>after</p>", rest);                                         // the rest of the mail is untouched
    }

    [Fact]
    public async Task Only_our_meta_is_a_meta_of_the_document()
    {
        var (_, body) = await SendAsync("<head><meta http-equiv=\"refresh\" content=\"0;url=https://example.com/\"><meta name=\"referrer\" content=\"unsafe-url\"><link rel=\"dns-prefetch\" href=\"//example.com\"><title>t</title></head><p>a</p>", images: false);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(body, "(?i)<meta[\\s/>]"));
        Assert.Empty(System.Text.RegularExpressions.Regex.Matches(body, "(?i)<link[\\s/>]"));
        Assert.DoesNotContain("unsafe-url", body);
        Assert.DoesNotContain("http-equiv", body);
        Assert.DoesNotContain("dns-prefetch", body);
    }

    [Fact]
    public void Taking_out_the_tags_is_linear_in_the_size_of_the_mail()
    {
        var hostile = string.Concat(Enumerable.Repeat("<meta ", 200_000)) + string.Concat(Enumerable.Repeat("<a title=\"", 100_000));
        var watch = System.Diagnostics.Stopwatch.StartNew();     // quadratic work would take minutes; the bound leaves room for a busy machine
        var result = LockedHtml.Prepare(hostile);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "took " + watch.Elapsed);
        Assert.DoesNotMatch(@"(?i)<(meta|link)[\s/>]", result[LockedHtml.Head.Length..]);
    }

    [Fact]
    public async Task Nothing_is_taken_out_of_a_mail_the_sandbox_is_the_safety()
    {
        var (_, body) = await SendAsync(Hostile, images: true);
        Assert.Contains("<script>alert(1)</script>", body);
        Assert.Contains("onerror=alert(1)", body);
        Assert.Contains("<form ", body);
        Assert.Contains("<iframe ", body);
    }

    [Fact]
    public void Long_words_wrap_and_a_blocked_picture_shows_no_broken_mark()
    {
        var blocked = LockedHtml.Prepare("<p>a</p>");
        Assert.Contains("overflow-wrap:break-word", blocked);
        Assert.Contains("a{overflow-wrap:anywhere}", blocked);
        Assert.Contains("img:not([src^=\"data:\" i]){opacity:0!important}", blocked);
        var allowed = LockedHtml.Prepare("<p>a</p>", allowOutsideImages: true);
        Assert.Contains("img[src^=\"http:\" i],img[src^=\"cid:\" i]{opacity:0!important}", allowed);      // the policy lets only https through
        Assert.DoesNotContain("img:not(", allowed);
        Assert.True(blocked.IndexOf("<style>", StringComparison.Ordinal) < blocked.IndexOf("<p>a</p>", StringComparison.Ordinal));      // the mail's own rules come later
    }

    [Fact]
    public async Task A_head_request_gets_the_headers_and_no_body_and_a_missing_mail_is_empty_html()
    {
        var (ctx, body) = await SendAsync(null, images: false, method: "HEAD");
        Assert.Equal("", body);
        Assert.Equal(PolicyWithoutImages, ctx.Response.Headers.ContentSecurityPolicy.Single());
        Assert.True(ctx.Response.ContentLength > 0);
        var (_, empty) = await SendAsync(null, images: false);
        Assert.StartsWith("<base target=\"_blank\">", empty);
    }

    [Fact]
    public void The_images_flag_is_read_only_as_images_equals_1()
    {
        HttpRequest Request(string query) { var c = new DefaultHttpContext(); c.Request.QueryString = new QueryString(query); return c.Request; }
        Assert.True(LockedHtml.ImagesRequested(Request("?images=1")));
        Assert.True(LockedHtml.ImagesRequested(Request("?a=b&images=1")));
        Assert.False(LockedHtml.ImagesRequested(Request("")));
        Assert.False(LockedHtml.ImagesRequested(Request("?images=0")));
        Assert.False(LockedHtml.ImagesRequested(Request("?images=true")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(100_000)]
    [InlineData(147_456)]
    public async Task Pictures_written_into_the_answer_are_data_addresses_under_the_same_policy(int size)
    {
        var data = new byte[size];
        new Random(1).NextBytes(data);
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        var html = "<p>Grüße</p><img src=\"mark-of-a-whole-test-7;\"><img src=\"mark-of-a-whole-test-0;\"><img src=\"mark-of-a-whole-test-0;\"> mark-of-a-whole-test- mark-of-a-whole-test-x mark-of-a-whole-test-9; end";
        await LockedHtml.Answer(html.Replace("mark-of-a-whole-test-7;", "mark-of-a-whole-test-1;"), "mark-of-a-whole-test-", [new Base.Web.Net.OutsidePicture(data, "image/png"), new Base.Web.Net.OutsidePicture([1], "image/gif")]).ExecuteAsync(ctx);
        var bytes = ((MemoryStream)ctx.Response.Body).ToArray();
        var png = "data:image/png;base64," + Convert.ToBase64String(data);
        var expected = LockedHtml.Prepare(html.Replace("mark-of-a-whole-test-7;", "data:image/gif;base64,AQ==").Replace("mark-of-a-whole-test-0;", png));
        Assert.Equal(expected, Encoding.UTF8.GetString(bytes));
        Assert.Equal(bytes.Length, ctx.Response.ContentLength);
        Assert.Equal(PolicyWithoutImages, ctx.Response.Headers.ContentSecurityPolicy.Single());
    }

    [Theory]
    [InlineData("")]
    [InlineData("m-")]
    public void An_empty_or_short_mark_for_pictures_is_refused(string mark) => Assert.Throws<ArgumentException>(() => LockedHtml.Answer("<p>x</p>", mark, []));

    [Fact]
    public void A_narrow_frame_keeps_a_wide_picture_inside_and_the_policy_stays()
    {
        Assert.Contains("@media (max-width:640px){img{max-width:min(100%,calc(100vw - 16px))!important;height:auto!important}td,th{overflow-wrap:anywhere}}", LockedHtml.Prepare("<img width=600>"));
        Assert.Equal(PolicyWithoutImages, LockedHtml.Policy(false));
    }

    // ---- the component ----

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h),
        HtmlWriterTests.Texts([("locked.title", "Embedded content"), ("locked.images_blocked", "Pictures are blocked."), ("locked.load_images", "Load pictures")]));

    [Fact]
    public void The_frame_is_sandboxed_without_scripts_the_own_origin_or_forms()
    {
        foreach (var frame in new[] { new LockedFrame("/mail/1/body"), new LockedFrame("/mail/1/body") { OutsideImages = true }, new LockedFrame("/mail/1/body") { LoadImagesHref = "/mail/1" } })
        {
            var html = Render(frame);
            var tag = System.Text.RegularExpressions.Regex.Match(html, "<iframe [^>]*>").Value;
            Assert.Contains("sandbox=\"allow-popups allow-popups-to-escape-sandbox\"", tag);
            Assert.Contains("referrerpolicy=\"no-referrer\"", tag);
            Assert.Contains("loading=\"lazy\"", tag);
            Assert.Contains("title=\"Embedded content\"", tag);
            Assert.DoesNotContain("allow-scripts", tag);
            Assert.DoesNotContain("allow-same-origin", tag);
            Assert.DoesNotContain("allow-forms", tag);
            Assert.DoesNotContain("allow-top-navigation", tag);
            Assert.DoesNotContain("srcdoc", tag);
        }
        Assert.Equal("allow-popups allow-popups-to-escape-sandbox", LockedFrame.Sandbox);
    }

    [Fact]
    public void While_pictures_are_blocked_a_plain_link_loads_them_and_after_it_the_frame_carries_the_flag()
    {
        var blocked = Render(new LockedFrame("/mail/1/body") { LoadImagesHref = "/mail/1?images=1" });
        Assert.Contains("src=\"/mail/1/body\"", blocked);
        Assert.Matches("<a class=\"btn neutral sm\" href=\"/mail/1\\?images=1\"[^>]*>(.(?!</a>))*Load pictures</a>", blocked);      // a small button in the notice's line
        Assert.Contains("Pictures are blocked.", blocked);
        Assert.DoesNotContain("<script", blocked);
        Assert.DoesNotContain("onclick", blocked);

        var allowed = Render(new LockedFrame("/mail/1/body") { OutsideImages = true, LoadImagesHref = "/mail/1?images=1" });
        Assert.Contains("src=\"/mail/1/body?images=1\"", allowed);
        Assert.DoesNotContain("Load pictures", allowed);                                                    // nothing to ask for any more
        Assert.Contains("src=\"/mail/1/body?a=b&amp;images=1\"", Render(new LockedFrame("/mail/1/body?a=b") { OutsideImages = true }));
        Assert.DoesNotContain("Load pictures", Render(new LockedFrame("/mail/1/body")));                    // no address given, no notice
    }

    [Theory]
    [InlineData("https://example.com/mail")]
    [InlineData("//example.com/mail")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<p>x</p>")]
    [InlineData("mail/1")]
    [InlineData("/\\example.com")]
    [InlineData("/mail/1\r\nx")]
    [InlineData("/")]
    [InlineData("")]
    public void A_frame_shows_only_an_endpoint_of_the_app_itself(string src) =>
        Assert.Throws<ArgumentException>(() => Render(new LockedFrame(src)));

    [Fact]
    public void A_second_address_is_loaded_by_a_script_and_without_script_it_is_the_only_one()
    {
        var html = Render(new LockedFrame("/mail/1/body") { ReplacedBy = "/mail/1/body?pictures=1", Size = LockedSize.Short });
        var swap = System.Text.RegularExpressions.Regex.Match(html, "<b-locked [^>]*>").Value;
        Assert.Contains("data-first=\"/mail/1/body\"", swap);
        Assert.Contains("data-then=\"/mail/1/body?pictures=1\"", swap);
        Assert.Contains("data-sandbox=\"allow-popups allow-popups-to-escape-sandbox\"", swap);
        Assert.Contains("locked-short", swap);
        var frame = Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<iframe [^>]*>")).Value;          // one frame in the markup: the second, inside noscript
        Assert.Contains("src=\"/mail/1/body?pictures=1\"", frame);
        Assert.Contains("sandbox=\"allow-popups allow-popups-to-escape-sandbox\"", frame);
        Assert.Contains("<noscript><iframe", html);
        Assert.DoesNotContain("<script", html);
    }

    [Fact]
    public void A_second_address_changes_nothing_of_the_policy_and_is_a_path_of_the_app()
    {
        // the second answer is served by the same class as the first: the content policy of the frame is exactly the one of every mail
        Assert.Equal(PolicyWithoutImages, LockedHtml.Policy(false));
        Assert.DoesNotContain("images=1", Render(new LockedFrame("/mail/1/body") { ReplacedBy = "/mail/1/body?pictures=1" }));
        Assert.Throws<ArgumentException>(() => Render(new LockedFrame("/mail/1/body") { ReplacedBy = "https://example.com/x" }));
    }

    [Fact]
    public void The_notice_takes_the_apps_own_words()
    {
        var html = HtmlWriterTests.Render((ref Html h) => new LockedFrame("/x") { LoadImagesHref = "/y", NoteKey = "a.note", LoadKey = "a.show" }.Write(ref h),
            HtmlWriterTests.Texts([("locked.title", "t"), ("a.note", "This mail looks suspicious."), ("a.show", "Show pictures")]));
        Assert.Contains("This mail looks suspicious.", html);
        Assert.Contains("Show pictures", html);
    }

    // ---- the plain-text variant ----

    [Fact]
    public void A_text_mail_is_escaped_and_only_web_addresses_are_links()
    {
        var html = Render(new PlainTextBody("a <script>alert(1)</script> b\nsee https://example.com/a?x=1&y=2, and (http://example.com/b). javascript:alert(1) data:text/html,x ftp://example.com/f \"https://example.com/q\""));
        Assert.DoesNotContain("<script", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Assert.Contains("<a href=\"https://example.com/a?x=1&amp;y=2\" target=\"_blank\" rel=\"noopener noreferrer\">https://example.com/a?x=1&amp;y=2</a>,", html);          // the comma is text
        Assert.Contains("(<a href=\"http://example.com/b\" target=\"_blank\" rel=\"noopener noreferrer\">http://example.com/b</a>).", html);
        Assert.Contains("href=\"https://example.com/q\"", html);
        Assert.DoesNotContain("href=\"javascript", html);
        Assert.DoesNotContain("href=\"data:", html);
        Assert.DoesNotContain("href=\"ftp:", html);
        Assert.Contains("javascript:alert(1) data:text/html,x ftp://example.com/f", html);                  // stays text
        Assert.Contains("b\nsee ", html);                                                                    // the line break is kept (the stylesheet shows it)
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(html, "<a ").Count);                    // three links
    }

    [Fact]
    public void An_address_with_a_control_or_format_character_stays_text()
    {
        var html = Render(new PlainTextBody("see https://example.com/\u202Egpj.exe and https://example.com/a\u200Bb and https://example.com/ok"));
        Assert.DoesNotContain("href=\"https://example.com/\u202E", html);
        Assert.DoesNotContain("\u200B\"", html.Replace("a\u200Bb", ""));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<a "));
        Assert.Contains("href=\"https://example.com/ok\"", html);
        Assert.Contains("https://example.com/\u202Egpj.exe", html);                                   // as text
    }

    [Fact]
    public void A_bare_scheme_and_markup_in_an_address_are_not_links()
    {
        var html = Render(new PlainTextBody("https:// and http://<b>x</b> and https://example.com/\"onmouseover=\"x"));
        Assert.DoesNotContain("<b>", html);
        Assert.DoesNotContain("onmouseover=\"x\"", html);
        Assert.DoesNotContain("<a href=\"https://\"", html);
        Assert.Contains("href=\"https://example.com/\"", html);
    }

    [Theory]
    [InlineData("<p>Hi Mia,</p><p>see you at 5.</p><p>Ben</p>", LockedSize.Short)]
    [InlineData("", LockedSize.Short)]
    [InlineData("<style>p{color:red;margin:0;padding:0;font-size:12px;line-height:1.2;border:0;background:none;text-decoration:none}</style><!-- <p>a</p><p>b</p><p>c</p><p>d</p><p>e</p><p>f</p> --><p>Hi</p>", LockedSize.Short)]
    [InlineData("<p>Hi</p><img src=x height=\"1\" width=\"1\">", LockedSize.Short)]
    [InlineData("<p>Hi</p><img src=x><p>a</p><p>b</p>", LockedSize.Medium)]
    [InlineData("<table><tr><td><img src=x></td></tr><tr><td><img src=y></td></tr><tr><td><img src=z></td></tr></table>", LockedSize.Long)]
    [InlineData("<p>never closed <b", LockedSize.Short)]
    public void The_height_is_guessed_from_the_text_and_the_pictures(string html, LockedSize size) => Assert.Equal(size, LockedHtml.SizeOf(html));

    [Fact]
    public void A_long_text_is_long_the_guess_is_linear_and_the_frame_carries_its_step()
    {
        Assert.Equal(LockedSize.Long, LockedHtml.SizeOf("<div>" + new string('x', 5000) + "</div>"));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        LockedHtml.SizeOf(string.Concat(Enumerable.Repeat("<b><!--", 400_000)));
        LockedHtml.SizeOf(string.Concat(Enumerable.Repeat("<style>", 400_000)));
        LockedHtml.SizeOf(new string('<', 2_000_000));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), watch.Elapsed.ToString());
        Assert.Contains("locked-frame locked-short", Render(new LockedFrame("/x") { Size = LockedSize.Short }));
        Assert.DoesNotContain("locked-short", Render(new LockedFrame("/x")));
    }

    [Fact]
    public void In_a_window_of_the_hub_the_hub_may_stand_around_the_frame_and_nobody_else()
    {
        var ctx = new DefaultHttpContext();
        ctx.Items[SecurityHeaders.FrameKey] = "https://hub.example.com";                  // what the middleware keeps for an embeddable app
        ctx.Response.Headers["X-Frame-Options"] = "DENY";
        LockedHtml.WriteHeaders(ctx, allowOutsideImages: false);
        Assert.Contains("frame-ancestors 'self' https://hub.example.com; base-uri", ctx.Response.Headers.ContentSecurityPolicy.ToString());
        Assert.False(ctx.Response.Headers.ContainsKey("X-Frame-Options"));

        var alone = new DefaultHttpContext();
        LockedHtml.WriteHeaders(alone, allowOutsideImages: false);
        Assert.Contains("frame-ancestors 'self'; base-uri", alone.Response.Headers.ContentSecurityPolicy.ToString());
        Assert.Equal("SAMEORIGIN", alone.Response.Headers["X-Frame-Options"].ToString());
    }
}
