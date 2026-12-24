using System.Net;
using System.Net.Sockets;
using System.Text;
using Base.Web.Net;
using Microsoft.Extensions.Logging;

namespace Base.Tests;

/// <summary>
/// The fetcher of pictures from outside (decision 1000): public https only, redirects by hand and checked again, never the app itself, real pictures only, limits counted while reading. No network: names are resolved by
/// Outbound's test hook, the first answers come from the test, everything else goes to the real guarded handler, which refuses before it connects.
/// </summary>
public class OutsidePicturesTests
{
    private const string Own = "mail.home.test";
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static IPAddress Ip(string text) => IPAddress.Parse(WebPushTests.Dotted(text));
    private static readonly IPAddress ThePublic = Ip("8_8_8_8"), TheOwn = Ip("9_9_9_9"), Elsewhere = Ip("9_9_9_10");

    private static HttpResponseMessage Picture(byte[]? data = null, HttpContent? content = null) => new(HttpStatusCode.OK) { Content = content ?? new ByteArrayContent(data ?? Png) };

    private static HttpResponseMessage To(string location)
    {
        var answer = new HttpResponseMessage(HttpStatusCode.Found);
        answer.Headers.TryAddWithoutValidation("Location", location);
        return answer;
    }

    /// <summary>The handler of a test: it answers what the test says, and sends everything else on to the guarded handler.</summary>
    private sealed class Net(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage?>> answer, HttpMessageHandler real, List<string> asked) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            lock (asked) asked.Add(request.RequestUri!.AbsoluteUri);
            if (await answer(request, ct) is { } said) return said;
            using var invoker = new HttpMessageInvoker(real, disposeHandler: false);
            return await invoker.SendAsync(request, ct);
        }
    }

    private sealed class Run
    {
        public readonly List<string> Asked = [];
        public required IReadOnlyDictionary<string, OutsidePicture?> Got { get; set; }
    }

    private static async Task<Run> Fetch(string[] addresses, Func<HttpRequestMessage, HttpResponseMessage?> answer, Func<string, IPAddress[]>? names = null, string? own = Own,
        long total = OutsidePictures.TotalBytes, TimeSpan? time = null, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage?>>? slow = null, CancellationToken ct = default)
    {
        var run = new Run { Got = new Dictionary<string, OutsidePicture?>() };
        Outbound.TestResolve.Value = names ?? (host => host == Own ? [TheOwn] : [ThePublic]);
        try
        {
            using var fetcher = new OutsidePictures(() => own, rules => new Net(slow ?? ((r, _) => Task.FromResult(answer(r))), OutsidePictures.Handler(rules), run.Asked), time);
            run.Got = await fetcher.FetchAsync(addresses, total, ct);
        }
        finally { Outbound.TestResolve.Value = null; }
        return run;
    }

    [Fact]
    public async Task A_public_picture_is_fetched_as_https_with_its_sniffed_type()
    {
        var run = await Fetch(["https://img.example.com/a.png", "http://img.example.com/b", "//img.example.com/c"], _ => Picture(content: new ByteArrayContent(Png) { Headers = { { "Content-Type", "text/html" } } }));
        Assert.All(run.Got.Values, p => Assert.Equal("image/png", p!.Type));
        Assert.Equal(3, run.Got.Count);
        Assert.Equal(["https://img.example.com/a.png", "https://img.example.com/b", "https://img.example.com/c"], run.Asked.Order().ToArray());
    }

    [Theory]
    [InlineData("https:~~127_0_0_1/x")]
    [InlineData("https:~~10_0_0_5/x")]
    [InlineData("https:~~[|||1]/x")]
    [InlineData("https:~~localhost/x")]
    [InlineData("https:~~printer.local/x")]
    [InlineData("https:~~nas/x")]
    [InlineData("https:~~img.example.com:8443/x")]
    [InlineData("http:~~img.example.com:8080/x")]
    [InlineData("https:~~user@img.example.com/x")]
    [InlineData("ftp:~~img.example.com/x")]
    [InlineData("data:image/png;base64,AA==")]
    public async Task A_private_or_unusual_address_is_never_asked(string address)
    {
        address = address.Replace("~~", "//").Replace("127_0_0_1", WebPushTests.Dotted("127_0_0_1")).Replace("10_0_0_5", WebPushTests.Dotted("10_0_0_5")).Replace('|', ':');
        var run = await Fetch([address], _ => Picture());
        Assert.Empty(run.Asked);
        Assert.Null(run.Got[address]);
    }

    [Theory]
    [InlineData("127_0_0_1")]
    [InlineData("10_1_2_3")]
    [InlineData("169_254_169_254")]
    [InlineData("||1")]
    public async Task A_name_that_resolves_to_a_private_address_is_refused_at_the_connection(string resolved)
    {
        var run = await Fetch(["https://evil.example.com/x"], _ => null, host => host == Own ? [TheOwn] : [Ip(resolved)]);
        Assert.Null(run.Got["https://evil.example.com/x"]);
    }

    [Theory]
    [InlineData("127_0_0_1")]
    [InlineData("10_1_2_3")]
    [InlineData("169_254_169_254")]
    [InlineData("||1")]
    public async Task A_redirect_from_a_public_name_to_a_name_that_resolves_inside_is_refused(string resolved)
    {
        var run = await Fetch(["https://img.example.com/a"], r => r.RequestUri!.Host == "img.example.com" ? To("https://inside.example.com/s") : null,
            host => host == "inside.example.com" ? [Ip(resolved)] : host == Own ? [TheOwn] : [ThePublic]);
        Assert.Null(run.Got["https://img.example.com/a"]);
        Assert.Equal(["https://img.example.com/a", "https://inside.example.com/s"], run.Asked);
    }

    [Theory]
    [InlineData("https:~~127_0_0_1/")]
    [InlineData("https:~~169_254_169_254/latest/meta-data/")]
    [InlineData("https:~~mail.home.test/base/x")]
    [InlineData("https:~~img.example.com:22/")]
    public async Task A_redirect_is_checked_like_the_first_address_before_it_is_asked(string location)
    {
        location = location.Replace("~~", "//");
        foreach (var n in new[] { "127_0_0_1", "169_254_169_254" }) location = location.Replace(n, WebPushTests.Dotted(n));
        var run = await Fetch(["https://img.example.com/a"], _ => To(location));
        Assert.Single(run.Asked);
        Assert.Null(run.Got["https://img.example.com/a"]);
    }

    [Fact]
    public async Task Three_redirects_are_followed_and_a_fourth_is_not()
    {
        HttpResponseMessage Hops(HttpRequestMessage r, int last) => int.Parse(r.RequestUri!.AbsolutePath.TrimStart('/'), System.Globalization.CultureInfo.InvariantCulture) is var n && n < last ? To("/" + (n + 1)) : Picture();
        Assert.NotNull((await Fetch(["https://img.example.com/0"], r => Hops(r, 3))).Got["https://img.example.com/0"]);
        var run = await Fetch(["https://img.example.com/0"], r => Hops(r, 4));
        Assert.Null(run.Got["https://img.example.com/0"]);
        Assert.Equal(4, run.Asked.Count);
    }

    [Theory]
    [InlineData("mail.home.test/x")]
    [InlineData("docker.home.test/x")]
    [InlineData("home.test/x")]
    [InlineData("a.mail.home.test./x")]
    public async Task A_name_under_the_apps_own_domain_is_never_asked(string name)
    {
        var address = "https://" + name;
        var run = await Fetch([address], _ => Picture());
        Assert.Empty(run.Asked);
    }

    [Fact]
    public void A_country_domain_of_two_parts_is_not_taken_for_the_owners()
    {
        Assert.False(OutsidePictures.IsOwnDomain("shop.co.uk", "example.co.uk"));
        Assert.True(OutsidePictures.IsOwnDomain("a.example.co.uk", "mail.example.co.uk"));
        Assert.False(OutsidePictures.IsOwnDomain("notexample.com", "mail.example.com"));
    }

    [Fact]
    public async Task A_name_that_leads_to_the_apps_own_public_address_is_refused()
    {
        var run = await Fetch(["https://other.example.com/x"], _ => null, _ => [TheOwn]);
        Assert.Null(run.Got["https://other.example.com/x"]);
        Assert.Contains("own", await Refusal(TheOwn));
    }

    private static async Task<string> Refusal(IPAddress own)
    {
        var rules = new OutboundRules(Refused: [new IPNetwork(own, 32)]);
        Outbound.TestResolve.Value = _ => [own];
        try
        {
            using var client = new HttpClient(OutsidePictures.Handler(rules));
            var thrown = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://other.example.com/"));
            return ((OutboundRefusedException)thrown.InnerException!).Code;
        }
        finally { Outbound.TestResolve.Value = null; }
    }

    [Fact]
    public async Task Without_a_public_address_or_one_that_cannot_be_looked_up_nothing_is_fetched()
    {
        var run = await Fetch(["https://img.example.com/x"], _ => Picture(), own: null);
        Assert.Empty(run.Asked);
        Assert.Empty(run.Got);
        run = await Fetch(["https://img.example.com/x"], _ => Picture(), host => host == Own ? [] : [ThePublic]);
        Assert.Empty(run.Asked);
        Assert.Empty(run.Got);
        Assert.NotNull((await Fetch(["https://img.example.com/x"], _ => Picture(), host => host == Own ? [Elsewhere] : [ThePublic])).Got["https://img.example.com/x"]);
    }

    private sealed class Lines : ILogger
    {
        public readonly List<string> Said = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Said.Add(formatter(state, exception));
    }

    [Fact]
    public async Task The_missing_address_is_said_in_the_log_once()
    {
        var log = new Lines();
        using var fetcher = new OutsidePictures(() => null, log: log);
        await fetcher.FetchAsync(["https://img.example.com/x"], 1000, default);
        await fetcher.FetchAsync(["https://img.example.com/x"], 1000, default);
        Assert.Contains("site.address", Assert.Single(log.Said));
    }

    [Fact]
    public async Task No_more_than_twenty_four_name_lookups_are_under_way_even_after_their_pictures_were_given_up()
    {
        var started = 0;
        var never = new TaskCompletionSource<IPAddress[]>();
        using var fetcher = new OutsidePictures(() => Own, time: TimeSpan.FromMilliseconds(100), lookup: host =>
        {
            if (host == Own) return Task.FromResult<IPAddress[]>([TheOwn]);
            Interlocked.Increment(ref started);
            return never.Task;
        });
        for (var round = 0; round < 3; round++)
            await fetcher.FetchAsync([.. Enumerable.Range(0, 30).Select(i => "https://" + "img" + round + "-" + i + ".example.com/x")], 1000, default);
        Assert.Equal(OutsidePictures.InAll, started);
        never.SetResult([]);
    }

    [Fact]
    public async Task The_own_name_is_looked_up_although_strangers_names_fill_every_slot()
    {
        var never = new TaskCompletionSource<IPAddress[]>();
        using var fetcher = new OutsidePictures(() => Own, rules => new Net((r, _) => Task.FromResult<HttpResponseMessage?>(r.RequestUri!.Host == "img.example.com" ? Picture() : null), OutsidePictures.Handler(rules), []),
            TimeSpan.FromMilliseconds(500), host => host == Own ? Task.FromResult<IPAddress[]>([TheOwn]) : never.Task);
        await fetcher.FetchAsync([.. Enumerable.Range(0, 30).Select(i => "https://" + "slow" + i + ".example.com/x")], 1000, default);
        var got = await fetcher.FetchAsync(["https://img.example.com/x"], 1000, default);
        Assert.NotNull(got["https://img.example.com/x"]);
        never.SetResult([]);
    }

    [Fact]
    public void The_owner_is_the_label_before_the_shared_suffix()
    {
        Assert.False(SharedSuffixes.SameOwner("evil.me.uk", "victim.me.uk"));
        Assert.False(SharedSuffixes.SameOwner("evil.onmicrosoft.com", "victim.onmicrosoft.com"));
        Assert.False(SharedSuffixes.SameOwner("evil.github.io", "github.io"));
        Assert.False(SharedSuffixes.SameOwner("a.s3.amazonaws.com", "b.s3.amazonaws.com"));
        Assert.True(SharedSuffixes.SameOwner("news.shop.co.uk", "shop.co.uk"));
        Assert.True(SharedSuffixes.SameOwner("news.shop.co.uk", "www.shop.co.uk"));
        Assert.True(SharedSuffixes.SameOwner("a.x.github.io", "b.x.github.io"));
        Assert.False(SharedSuffixes.SameOwner("a.github.io", "b.github.io"));
        Assert.False(SharedSuffixes.SameOwner("evil.blob.core.windows.net", "victim.blob.core.windows.net"));
        Assert.False(SharedSuffixes.SameOwner("evil.web.core.windows.net", "victim.web.core.windows.net"));
        Assert.True(SharedSuffixes.SameOwner("click.example.com", "news.example.com"));
        Assert.False(OutsidePictures.IsOwnDomain("other.github.io", "mail.github.io"));
    }

    [Theory]
    [InlineData("<svg xmlns=\"x\"/>")]
    [InlineData("<?xml version=\"1.0\"?><svg/>")]
    public async Task An_svg_is_refused(string text)
    {
        var run = await Fetch(["https://img.example.com/x.svg"], _ => Picture(content: new StringContent(text, Encoding.UTF8, "image/svg+xml")));
        Assert.Null(run.Got["https://img.example.com/x.svg"]);
    }

    [Theory]
    [InlineData("<html>not found</html>", HttpStatusCode.OK)]
    [InlineData("%PDF-1.7", HttpStatusCode.OK)]
    [InlineData("", HttpStatusCode.OK)]
    public async Task A_wrong_type_is_refused_whatever_the_server_calls_it(string body, HttpStatusCode status)
    {
        var run = await Fetch(["https://img.example.com/x"], _ => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "image/png") });
        Assert.Null(run.Got["https://img.example.com/x"]);
    }

    /// <summary>A body that says it is short and is long.</summary>
    private sealed class Lying(int bytes) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new NotSupportedException();
        protected override Task<Stream> CreateContentReadStreamAsync()
        {
            var data = new byte[bytes];
            Png.CopyTo(data, 0);
            return Task.FromResult<Stream>(new MemoryStream(data));
        }
        protected override bool TryComputeLength(out long length) { length = 10; return true; }
    }

    [Fact]
    public async Task Too_big_is_refused_although_the_announced_length_is_small()
    {
        var run = await Fetch(["https://img.example.com/big", "https://img.example.com/fits"], r => Picture(content: new Lying(r.RequestUri!.AbsolutePath == "/big" ? OutsidePictures.PictureBytes + 1 : OutsidePictures.PictureBytes)));
        Assert.Null(run.Got["https://img.example.com/big"]);
        Assert.Equal(OutsidePictures.PictureBytes, run.Got["https://img.example.com/fits"]!.Data.Length);
    }

    [Fact]
    public async Task The_pictures_of_one_mail_stay_within_the_total_and_within_sixty()
    {
        var run = await Fetch([.. Enumerable.Range(0, 3).Select(i => "https://img.example.com/" + i)], _ => Picture(), total: Png.Length * 2);
        Assert.Equal(2, run.Got.Values.Count(p => p is not null));
        run = await Fetch([.. Enumerable.Range(0, 70).Select(i => "https://img.example.com/" + i)], _ => Picture());
        Assert.Equal(OutsidePictures.MaxPictures, run.Asked.Count);
    }

    [Fact]
    public async Task At_most_six_at_a_time_for_one_mail()
    {
        int now = 0, most = 0;
        await Fetch([.. Enumerable.Range(0, 30).Select(i => "https://img.example.com/" + i)], _ => null, slow: async (_, ct) =>
        {
            var n = Interlocked.Increment(ref now);
            lock (Png) most = Math.Max(most, n);
            await Task.Delay(20, ct);
            Interlocked.Decrement(ref now);
            return Picture();
        });
        Assert.Equal(OutsidePictures.PerCall, most);
    }

    [Fact]
    public async Task A_slow_picture_is_given_up_and_the_callers_deadline_keeps_what_has_arrived()
    {
        async Task<HttpResponseMessage?> Answer(HttpRequestMessage r, CancellationToken ct)
        {
            if (r.RequestUri!.AbsolutePath == "/slow") await Task.Delay(TimeSpan.FromMinutes(1), ct);
            return Picture();
        }
        var run = await Fetch(["https://img.example.com/slow", "https://img.example.com/fast"], _ => null, time: TimeSpan.FromMilliseconds(200), slow: Answer);
        Assert.Null(run.Got["https://img.example.com/slow"]);
        Assert.NotNull(run.Got["https://img.example.com/fast"]);

        using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        run = await Fetch(["https://img.example.com/slow", "https://img.example.com/fast"], _ => null, slow: Answer, ct: deadline.Token);
        Assert.NotNull(run.Got["https://img.example.com/fast"]);
        Assert.False(run.Got.ContainsKey("https://img.example.com/slow"));          // not finished: it may be asked again
    }

    [Fact]
    public async Task A_real_answer_over_a_socket_is_counted_as_it_comes_and_the_request_says_nothing_about_the_person()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var head = new StringBuilder();
        var served = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            var stream = client.GetStream();
            var buffer = new byte[4096];
            while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal)) head.Append(Encoding.ASCII.GetString(buffer, 0, await stream.ReadAsync(buffer)));
            await stream.WriteAsync("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n"u8.ToArray());
            var chunk = new byte[64 * 1024];
            Png.CopyTo(chunk, 0);
            try
            {
                for (var i = 0; i < 200; i++)       // 12 MB, and no length announced
                {
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(chunk.Length.ToString("x", System.Globalization.CultureInfo.InvariantCulture) + "\r\n"));
                    await stream.WriteAsync(chunk);
                    await stream.WriteAsync("\r\n"u8.ToArray());
                }
                await stream.WriteAsync("0\r\n\r\n"u8.ToArray());
            }
            catch (IOException) { /* the fetcher hung up: that is the point */ }
        });
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var plain = new HttpMessageInvoker(new SocketsHttpHandler { UseCookies = false, ActivityHeadersPropagator = null });
        using var activity = new System.Diagnostics.Activity("a page's request").Start();
        var run = await Fetch(["https://img.example.com/x"], _ => null, slow: (r, ct) =>
        {
            var local = new HttpRequestMessage(HttpMethod.Get, "http://localhost:" + port + "/x");
            foreach (var h in r.Headers) local.Headers.TryAddWithoutValidation(h.Key, h.Value);
            return plain.SendAsync(local, ct)!;
        });
        await served.WaitAsync(TimeSpan.FromSeconds(30));
        listener.Stop();
        Assert.Null(run.Got["https://img.example.com/x"]);
        var sent = head.ToString();
        Assert.Contains("User-Agent: " + OutsidePictures.UserAgent + "\r\n", sent);
        foreach (var header in new[] { "Cookie", "Referer", "Accept-Encoding", "traceparent", "Authorization" }) Assert.DoesNotContain(header + ":", sent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_guarded_handler_sends_no_trace_and_follows_nothing_by_itself()
    {
        using var handler = OutsidePictures.Handler(new OutboundRules());
        Assert.Null(handler.ActivityHeadersPropagator);
        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.False(handler.UseProxy);
        Assert.Equal(DecompressionMethods.None, handler.AutomaticDecompression);
    }
}
