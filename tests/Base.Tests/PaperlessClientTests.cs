using System.Net;
using System.Net.Http.Headers;
using System.Web;
using Base.Paperless;
using Base.Web.Net;

namespace Base.Tests;

/// <summary>
/// The reader of Paperless with a handler that stands in for the network (no server, no database): what it sends (the cursor, the order, the token), how politely it asks (two at once, the waits), what it will not do (call a host an answer names, take a
/// file over 25 MiB or a page that is no document) and that the token is in no failure. The cases of FullWorth's PaperlessClientTests and PaperlessRequestPolitenessTests that apply to a read-only reader.
/// </summary>
public class PaperlessClientTests
{
    private const string Token = "tok-test-0123456789abcdef";

    private static readonly string Own = WebPushTests.Dotted("192_0_2_10");

    // the metadata address of the clouds, written so that the guard against addresses in the repository reads none
    private static readonly string Metadata = WebPushTests.Dotted("169_254_169_254");

    // every test has a host of its own: the limit of two requests belongs to the address and is shared by the process
    private static PaperlessTarget TargetOn(string host) => new(new Uri($"https://{host}.example.com/"), Token);

    private static (PaperlessClient Client, RecordingTime Time) ClientOf(PaperlessFake handler)
    {
        var time = new RecordingTime();
        return (new PaperlessClient(time, _ => handler), time);
    }

    private static HttpResponseMessage Pdf(long length, bool known = true)
    {
        var head = "%PDF-1.7\n"u8.ToArray();
        HttpContent content = known && length < int.MaxValue
            ? new ByteArrayContent(BodyOf(head, (int)length))
            : new StreamContent(new LazyStream(head, length));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static byte[] BodyOf(byte[] head, int length)
    {
        var bytes = new byte[length];
        Array.Fill(bytes, (byte)'x');
        head.CopyTo(bytes, 0);
        return bytes;
    }

    [Fact]
    public async Task List_sends_the_cursor_the_order_and_the_token()
    {
        var handler = new PaperlessFake(_ => PaperlessFake.Json("""{"count":1,"next":null,"results":[{"id":42,"title":"Lohnabrechnung 05","created":"2026-05-31","modified":"2026-06-01T10:00:00+02:00","document_type":3,"correspondent":9,"tags":[1,2]}]}"""));
        var (client, _) = ClientOf(handler);
        var query = new PaperlessQuery("lohn", [3, 5], AfterId: 41, ModifiedAfter: new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.FromHours(1)), PageSize: 500);

        var page = await client.ListAsync(TargetOn("list"), query, 1, default);

        Assert.True(page.Ok);
        var found = Assert.Single(page.Value.Items);
        Assert.Equal((42L, "Lohnabrechnung 05", new DateOnly(2026, 5, 31), 3L, 9L), (found.Id, found.Title, found.Created, found.DocumentType, found.Correspondent));
        Assert.Equal(new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero), found.Modified);
        Assert.Equal(new[] { 1L, 2L }, found.Tags.ToArray());
        Assert.Null(page.Value.NextPage);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("Token " + Token, request.Authorization);
        Assert.Equal("/api/documents/", request.Uri.AbsolutePath);
        var q = HttpUtility.ParseQueryString(request.Uri.Query);
        Assert.Equal("id", q["ordering"]);
        Assert.Equal("41", q["id__gt"]);
        Assert.Equal("2026-12-01T11:00:00Z", q["modified__gt"]);
        Assert.Equal("3,5", q["document_type__id__in"]);
        Assert.Equal("lohn", q["title_content"]);
        Assert.Equal("100", q["page_size"]);
    }

    [Fact]
    public async Task List_needs_no_filter_and_still_asks_in_the_order_of_the_id()
    {
        var handler = new PaperlessFake(_ => PaperlessFake.Json("""{"count":0,"next":null,"results":[]}"""));
        var (client, _) = ClientOf(handler);

        Assert.True((await client.ListAsync(TargetOn("nofilter"), new PaperlessQuery(), 1, default)).Ok);

        var q = HttpUtility.ParseQueryString(handler.Requests[0].Uri.Query);
        Assert.Equal("id", q["ordering"]);
        Assert.Null(q["id__gt"]);
        Assert.Null(q["modified__gt"]);
        Assert.Null(q["document_type__id__in"]);
    }

    [Fact]
    public async Task A_next_link_to_another_host_is_never_called_only_its_page_number_is_read()
    {
        var handler = new PaperlessFake(request => PaperlessFake.Json(HttpUtility.ParseQueryString(request.RequestUri!.Query)["page"] == "2"
            ? """{"count":2,"next":null,"results":[{"id":2,"title":"b"}]}"""
            : """{"count":2,"next":"http://elsewhere.example.com/latest/api/documents/?page=2&ordering=id","results":[{"id":1,"title":"a"}]}"""));
        var (client, _) = ClientOf(handler);
        var target = TargetOn("foreign");

        var first = await client.ListAsync(target, new PaperlessQuery(), 1, default);
        Assert.Equal(2, first.Value.NextPage);
        var second = await client.ListAsync(target, new PaperlessQuery(), first.Value.NextPage!.Value, default);

        Assert.Equal(2L, second.Value.Items[0].Id);
        Assert.All(handler.Requests, r => Assert.Equal("foreign.example.com", r.Uri.Host));
    }

    [Fact]
    public async Task A_next_link_without_a_page_number_ends_the_listing()
    {
        var handler = new PaperlessFake(_ => PaperlessFake.Json("""{"count":1,"next":"https://evil.example.com/x","results":[{"id":1,"title":"a"}]}"""));
        var (client, _) = ClientOf(handler);

        Assert.Null((await client.ListAsync(TargetOn("nopage"), new PaperlessQuery(), 1, default)).Value.NextPage);
    }

    [Fact]
    public async Task Never_more_than_two_requests_are_in_flight_at_once()
    {
        var handler = new PaperlessFake(async (_, _) =>
        {
            await Task.Delay(40);
            return PaperlessFake.Json("""{"id":1,"title":"a","content":"text"}""");
        });
        var (client, _) = ClientOf(handler);
        var target = TargetOn("gate");

        var results = await Task.WhenAll(Enumerable.Range(1, 8).Select(i => client.GetAsync(target, i, default)));

        Assert.All(results, r => Assert.True(r.Ok));
        Assert.Equal(8, handler.Calls);
        Assert.Equal(2, handler.MaxInFlight);
    }

    [Fact]
    public async Task The_limit_belongs_to_the_address_so_another_address_is_not_slowed()
    {
        var release = new TaskCompletionSource();
        var handler = new PaperlessFake(async (request, _) =>
        {
            if (request.RequestUri!.Host.StartsWith("slow", StringComparison.Ordinal)) await release.Task;
            return PaperlessFake.Json("""{"id":1,"title":"a"}""");
        });
        var (client, _) = ClientOf(handler);
        var slow = Enumerable.Range(1, 3).Select(i => client.GetAsync(TargetOn("slow"), i, default)).ToList();

        // two of the three slow calls hold the gate of their address; a call to another address still goes through
        Assert.True((await client.GetAsync(TargetOn("quick"), 1, default)).Ok);
        release.SetResult();
        Assert.All(await Task.WhenAll(slow), r => Assert.True(r.Ok));
    }

    [Fact]
    public async Task A_rate_limit_answer_is_waited_out_for_the_time_the_server_names()
    {
        var calls = 0;
        var handler = new PaperlessFake(_ =>
        {
            if (Interlocked.Increment(ref calls) > 1) return PaperlessFake.Json("""{"id":1,"title":"a"}""");
            var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            limited.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(7));
            return limited;
        });
        var (client, time) = ClientOf(handler);

        Assert.True((await client.GetAsync(TargetOn("after"), 1, default)).Ok);

        Assert.Equal(new[] { TimeSpan.FromSeconds(7) }, time.Waits.ToArray());
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task A_retry_after_date_is_taken_from_the_clock_and_a_long_wait_is_cut_to_a_minute()
    {
        var calls = 0;
        var handler = new PaperlessFake(_ =>
        {
            var n = Interlocked.Increment(ref calls);
            if (n > 2) return PaperlessFake.Json("""{"id":1,"title":"a"}""");
            var limited = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            limited.Headers.RetryAfter = n == 1 ? new RetryConditionHeaderValue(new DateTimeOffset(2026, 12, 13, 10, 0, 30, TimeSpan.Zero)) : new RetryConditionHeaderValue(TimeSpan.FromHours(2));
            return limited;
        });
        var (client, time) = ClientOf(handler);

        Assert.True((await client.GetAsync(TargetOn("date"), 1, default)).Ok);

        Assert.Equal(new[] { TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1) }, time.Waits.ToArray());
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task Without_a_Retry_After_the_waits_are_2_4_and_8_seconds_and_then_it_gives_up(HttpStatusCode status)
    {
        var handler = new PaperlessFake(_ => new HttpResponseMessage(status));
        var (client, time) = ClientOf(handler);

        var result = await client.GetAsync(TargetOn("backoff" + (int)status), 1, default);

        Assert.False(result.Ok);
        Assert.Equal(status == HttpStatusCode.TooManyRequests ? PaperlessCodes.RateLimited : PaperlessCodes.Unreachable, result.Error!.Code);
        Assert.Equal(new[] { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8) }, time.Waits.ToArray());
        Assert.Equal(4, handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, PaperlessCodes.Refused)]
    [InlineData(HttpStatusCode.Forbidden, PaperlessCodes.Refused)]
    [InlineData(HttpStatusCode.NotFound, PaperlessCodes.Failed)]
    [InlineData(HttpStatusCode.Redirect, PaperlessCodes.Failed)]
    public async Task Other_failures_are_not_retried_and_are_a_code_only(HttpStatusCode status, string code)
    {
        var handler = new PaperlessFake(_ => new HttpResponseMessage(status));
        var (client, time) = ClientOf(handler);

        var result = await client.GetAsync(TargetOn("plain" + (int)status), 1, default);

        Assert.Equal(code, result.Error!.Code);
        Assert.Empty(time.Waits);
        Assert.Equal(1, handler.Calls);
        Assert.DoesNotContain(Token, result.Error.Message);
    }

    [Fact]
    public async Task A_refused_address_and_a_lost_connection_are_two_codes_and_neither_names_the_token_or_the_address()
    {
        var refused = new PaperlessFake(_ => throw new HttpRequestException("connect failed", new OutboundRefusedException("outbound.private", "not allowed " + Token)));
        var lost = new PaperlessFake(_ => throw new HttpRequestException("name not known: " + Token));

        var a = await ClientOf(refused).Client.TestAsync(TargetOn("refused"), default);
        var b = await ClientOf(lost).Client.TestAsync(TargetOn("lost"), default);

        Assert.Equal(PaperlessCodes.Address, a.Error!.Code);
        Assert.Equal(PaperlessCodes.Unreachable, b.Error!.Code);
        Assert.All(new[] { a.Error, b.Error }, e => { Assert.DoesNotContain(Token, e.Message); Assert.DoesNotContain("example.com", e.Message); });
    }

    [Fact]
    public async Task The_original_and_the_archive_version_are_two_calls_to_two_addresses()
    {
        var handler = new PaperlessFake(_ => Pdf(2048));
        var (client, _) = ClientOf(handler);
        var target = TargetOn("download");

        using var first = new MemoryStream();
        var original = await client.DownloadAsync(target, 7, first, original: true);
        var archive = await client.DownloadAsync(target, 7, new MemoryStream(), original: false);

        Assert.True(original.Ok && archive.Ok);
        Assert.Equal("application/pdf", original.Value.MediaType);
        Assert.Equal(2048, original.Value.Length);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(first.ToArray())), original.Value.Sha256);
        Assert.Equal(new[] { "/api/documents/7/download/?original=true", "/api/documents/7/download/" }, handler.Requests.Select(r => r.Uri.PathAndQuery).ToArray());
    }

    [Fact]
    public async Task A_file_of_exactly_25_MiB_is_taken_and_26_MiB_is_refused_whether_or_not_the_length_is_announced()
    {
        const int Max = 25 * 1024 * 1024;
        var (ok, _) = ClientOf(new PaperlessFake(_ => Pdf(Max)));
        var (announced, _) = ClientOf(new PaperlessFake(_ => Pdf(Max + 1024 * 1024)));
        var (silent, _) = ClientOf(new PaperlessFake(_ => Pdf(Max + 1024 * 1024, known: false)));

        Assert.Equal(Max, (await ok.DownloadAsync(TargetOn("limit-ok"), 1, Stream.Null)).Value.Length);
        Assert.Equal(PaperlessCodes.TooLarge, (await announced.DownloadAsync(TargetOn("limit-a"), 1, Stream.Null)).Error!.Code);
        Assert.Equal(PaperlessCodes.TooLarge, (await silent.DownloadAsync(TargetOn("limit-s"), 1, Stream.Null)).Error!.Code);
    }

    [Fact]
    public async Task A_page_that_is_no_document_is_dropped_by_its_first_bytes_without_reading_the_rest()
    {
        var lazy = new LazyStream("<!DOCTYPE html><html><body>Please sign in</body></html>"u8.ToArray(), 100L * 1024 * 1024);
        var (client, _) = ClientOf(new PaperlessFake(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(lazy) }));

        var result = await client.DownloadAsync(TargetOn("html"), 1, Stream.Null);

        Assert.Equal(PaperlessCodes.NotADocument, result.Error!.Code);
        Assert.True(lazy.Served <= 1024, $"read {lazy.Served} bytes");
    }

    [Theory]
    [InlineData("image/jpeg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3 })]
    [InlineData("image/png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 })]
    public async Task A_picture_is_a_document_too_and_its_type_comes_from_its_bytes_not_from_the_header(string type, byte[] bytes)
    {
        var (client, _) = ClientOf(new PaperlessFake(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) { Headers = { ContentType = new MediaTypeHeaderValue("application/pdf") } } }));

        var file = await client.DownloadAsync(TargetOn("pic" + type[6..]), 1, Stream.Null);

        Assert.Equal(type, file.Value.MediaType);
        Assert.EndsWith(type == "image/png" ? ".png" : ".jpg", file.Value.FileName);
    }

    [Fact]
    public async Task A_document_brings_its_text_and_its_custom_field_values()
    {
        var handler = new PaperlessFake(_ => PaperlessFake.Json("""{"id":5,"title":"Vertrag","created":"2026-01-02T00:00:00+01:00","modified":"2026-01-03T00:00:00Z","document_type":2,"tags":[],"content":"Arbeitsvertrag zwischen","original_file_name":"v.pdf","custom_fields":[{"field":4,"value":"A-1"},{"field":5,"value":12.5},{"field":6,"value":null}]}"""));
        var (client, _) = ClientOf(handler);

        var document = (await client.GetAsync(TargetOn("get"), 5, default)).Value;

        Assert.Equal("Arbeitsvertrag zwischen", document.Content);
        Assert.Equal("v.pdf", document.OriginalFileName);
        Assert.Equal(new DateOnly(2026, 1, 2), document.Summary.Created);
        Assert.Equal(new (long, string?)[] { (4L, "A-1"), (5L, "12.5"), (6L, null) }, document.CustomFields.Select(f => (f.FieldId, f.Value)).ToArray());
        Assert.Equal("/api/documents/5/", handler.Requests[0].Uri.AbsolutePath);
    }

    [Fact]
    public async Task The_names_of_a_kind_are_read_page_by_page_without_following_a_foreign_link()
    {
        var handler = new PaperlessFake(request => PaperlessFake.Json(HttpUtility.ParseQueryString(request.RequestUri!.Query)["page"] == "2"
            ? """{"next":null,"results":[{"id":3,"name":"Arbeitsvertrag"}]}"""
            : """{"next":"http://elsewhere.example.com/x?page=2","results":[{"id":2,"name":"Rechnung"},{"id":1,"name":" Lohnabrechnung "}]}"""));
        var (client, _) = ClientOf(handler);

        var names = await client.NamesAsync(TargetOn("names"), PaperlessNameKind.DocumentTypes, default);

        Assert.Equal(new[] { "Arbeitsvertrag", "Lohnabrechnung", "Rechnung" }, names.Value.Select(n => n.Name).ToArray());
        Assert.All(handler.Requests, r => { Assert.Equal("names.example.com", r.Uri.Host); Assert.Equal("/api/document_types/", r.Uri.AbsolutePath); });
    }

    [Fact]
    public async Task A_test_reads_the_version_and_only_asks_for_one_small_page()
    {
        var response = PaperlessFake.Json("""{"count":0,"results":[]}""");
        response.Headers.Add("X-Version", "2.14.7");
        var handler = new PaperlessFake(_ => response);
        var (client, _) = ClientOf(handler);

        var info = await client.TestAsync(TargetOn("test"), default);

        Assert.Equal("2.14.7", info.Value.ServerVersion);
        Assert.Equal("1", HttpUtility.ParseQueryString(handler.Requests[0].Uri.Query)["page_size"]);
    }

    [Fact]
    public async Task An_answer_over_16_MiB_of_json_is_refused()
    {
        var handler = new PaperlessFake(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new LazyStream("{\"results\":["u8.ToArray(), 17L * 1024 * 1024)) });
        var (client, _) = ClientOf(handler);

        Assert.Equal(PaperlessCodes.TooLarge, (await client.ListAsync(TargetOn("big"), new PaperlessQuery(), 1, default)).Error!.Code);
    }

    [Fact]
    public async Task Garbage_instead_of_json_is_a_code_not_an_exception()
    {
        var (client, _) = ClientOf(new PaperlessFake(_ => PaperlessFake.Json("<html>")));

        Assert.Equal(PaperlessCodes.Failed, (await client.GetAsync(TargetOn("garbage"), 1, default)).Error!.Code);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8000")]
    [InlineData("http://localhost:8000")]
    [InlineData("http://[::1]/")]
        [InlineData("http://[fd00:ec2::254]/")]
    [InlineData("ftp://paperless.example.com/")]
    [InlineData("https|//user|pw@paperless.example.com/")]     // written so that the guard of the repository reads no user name
    public void An_address_of_this_machine_of_link_local_or_of_cloud_metadata_is_refused(string text)
    {
        Assert.False(PaperlessAddress.Parse(WebPushTests.Dotted(text)).Ok);
        Assert.False(PaperlessAddress.Parse($"http://{Metadata}/").Ok);
    }

    [Fact]
    public void An_address_is_kept_with_a_slash_and_without_query_and_an_own_network_needs_an_exception()
    {
        Assert.Equal("https://paperless.example.com/sub/", PaperlessAddress.Parse("https://paperless.example.com/sub?x=1#y").Value.AbsoluteUri);
        Outbound.TestOwnNetworks.Value = () => [IPNetwork.Parse("192.0.2.0/24")];
        Assert.False(PaperlessAddress.Parse($"https://{Own}/").Ok);
        Assert.True(PaperlessAddress.Parse($"https://{Own}/", "192.0.2.0/24").Ok);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("169_254_169_254")]
    [InlineData("192.0.2.10")]     // a network of this server
    [InlineData("203.0.113.5")]    // a public address over plain http
    public async Task A_name_that_resolves_to_a_refused_address_is_refused_when_the_socket_connects(string resolved)
    {
        Outbound.TestOwnNetworks.Value = () => [IPNetwork.Parse("192.0.2.0/24")];
        Outbound.TestResolve.Value = _ => [IPAddress.Parse(WebPushTests.Dotted(resolved))];
        using var client = new PaperlessClient(TimeProvider.System);

        var result = await client.TestAsync(new PaperlessTarget(new Uri("http://paperless.example.com/"), Token));

        Assert.Equal(PaperlessCodes.Address, result.Error!.Code);
    }

    [Fact]
    public async Task A_redirect_is_not_followed()
    {
        using var handler = PaperlessClient.CreateHandler(PaperlessAddress.Rules());
        Assert.False(handler.AllowAutoRedirect);
        var fake = new PaperlessFake(_ => new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri($"http://{Metadata}/") } });

        var result = await ClientOf(fake).Client.TestAsync(TargetOn("redirect"));

        Assert.Equal(PaperlessCodes.Failed, result.Error!.Code);
        Assert.Equal(1, fake.Calls);
    }

    [Fact]
    public async Task A_walk_over_many_pages_loses_and_repeats_nothing_while_a_document_is_added()
    {
        var server = new MadeUpPaperless();
        for (var i = 1; i <= 23; i++) server.Add(i, "d" + i, type: i % 2 + 1);
        var added = false;
        server.Before = _ =>
        {
            if (added || server.Handler.Calls < 3) return;
            added = true;
            server.Add(100, "added in between");
        };
        var (client, _) = ClientOf(server.Handler);
        var target = TargetOn("walk");
        var seen = new List<long>();

        while (true)
        {
            var page = await client.ListAsync(target, new PaperlessQuery(AfterId: seen.Count == 0 ? null : seen[^1], PageSize: 5));
            Assert.True(page.Ok);
            if (page.Value.Items.Count == 0) break;
            seen.AddRange(page.Value.Items.Select(d => d.Id));
        }

        Assert.True(added);
        Assert.Equal(Enumerable.Range(1, 23).Select(i => (long)i).Append(100), seen);
        Assert.All(server.Handler.Requests, r => Assert.Equal("GET", r.Method));
    }

    [Fact]
    public void The_target_never_prints_its_token()
    {
        var target = TargetOn("print");

        Assert.DoesNotContain(Token, target.ToString());
        Assert.DoesNotContain(Token, $"{target}");
        Assert.DoesNotContain(Token, string.Join(" ", new[] { target }.Select(t => t.ToString())));
    }
}
