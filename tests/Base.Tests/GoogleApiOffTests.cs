using System.Net;
using System.Text;
using Base.Web;

namespace Base.Tests;

/// <summary>Decision 1058: Google refuses because an API is off in the person's Google project. The list is fixed, the API is told by the request, and nothing of Google's answer but the digits of the project is kept. All numbers are made up.</summary>
public class GoogleApiOffTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Drive = "https://www.googleapis.com/drive/v3/about";

    internal const string Disabled = """
        {"error":{"code":403,"message":"Google Drive API has not been used in project 123456789012 before or it is disabled. Enable it by visiting https://evil.example/x","errors":[{"reason":"accessNotConfigured","domain":"usageLimits"}],"status":"PERMISSION_DENIED",
        "details":[{"@type":"type.googleapis.com/google.rpc.ErrorInfo","reason":"SERVICE_DISABLED","metadata":{"consumer":"projects/123456789012","service":"drive.googleapis.com"}}]}}
        """;

    internal static HttpResponseMessage Refusal(string body, HttpStatusCode status = HttpStatusCode.Forbidden, string type = "application/json") =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, type) };

    internal sealed class Answers(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer());
    }

    private static async Task<(GoogleApiState State, string Read)> CallAsync(HttpResponseMessage answer, string address = Drive, GoogleApiState? state = null)
    {
        state ??= new GoogleApiState();
        using var client = new HttpMessageInvoker(new GoogleApiOffHandler(state, new Answers(() => answer)));
        var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Get, address), Ct);
        return (state, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public void The_list_is_one_place_for_the_scopes_the_guide_and_the_addresses()
    {
        var asked = new[] { "https://www.googleapis.com/auth/tasks", "https://www.googleapis.com/auth/calendar.events", "https://www.googleapis.com/auth/drive.readonly", "https://scope.example/a" };
        Assert.Equal([GoogleApis.Tasks, GoogleApis.Calendar, GoogleApis.Drive], GoogleApis.Of(asked));
        Assert.Equal(["tasks.googleapis.com", "calendar-json.googleapis.com", "drive.googleapis.com"], OutsideProviders.Google(asked, "/x", OutsideDoorTests.Who).GuideApis);
        Assert.Equal([GoogleApis.Calendar, GoogleApis.Tasks, GoogleApis.Drive], GoogleApis.All);
    }

    [Theory]
    [InlineData("https://www.googleapis.com/calendar/v3/users/me/calendarList", "calendar-json.googleapis.com")]
    [InlineData("https://tasks.googleapis.com/tasks/v1/users/@me/lists", "tasks.googleapis.com")]
    [InlineData("https://www.googleapis.com/tasks/v1/users/@me/lists", "tasks.googleapis.com")]
    [InlineData("https://www.googleapis.com/upload/drive/v3/files", "drive.googleapis.com")]
    [InlineData("https://www.googleapis.com/oauth2/v3/userinfo", null)]
    [InlineData("http://www.googleapis.com/drive/v3/about", null)]
    [InlineData("https://www.googleapis.com:8443/drive/v3/about", null)]
    [InlineData("https://www.googleapis.com.example.com/drive/v3/about", null)]
    [InlineData("https://example.com/drive/v3/about", null)]
    public void The_API_is_told_by_the_address_asked(string address, string? id) => Assert.Equal(id, GoogleApis.At(new Uri(address))?.Id);

    [Theory]
    [InlineData("123456789012", "?project=123456789012")]
    [InlineData("12345678901234567890", "?project=12345678901234567890")]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("123456789012345678901", "")]
    [InlineData("1&authuser=2", "")]
    [InlineData("12/../..", "")]
    [InlineData("12\n", "")]
    [InlineData("\u0661\u0662\u0663", "")]          // digits of another script
    public void The_address_at_Google_is_the_fixed_page_and_digits_only(string? project, string added) =>
        Assert.Equal("https://console.cloud.google.com/apis/library/drive.googleapis.com" + added, GoogleApis.EnableUrl(GoogleApis.Drive, project));

    [Fact]
    public async Task A_refusal_for_an_API_that_is_off_is_remembered_and_the_caller_reads_the_whole_answer()
    {
        var (state, read) = await CallAsync(Refusal(Disabled));
        Assert.Equal(Disabled, read);
        var off = state.Off(GoogleApis.Drive)!;
        Assert.Equal(("123456789012", "https://console.cloud.google.com/apis/library/drive.googleapis.com?project=123456789012"), (off.ProjectNumber, off.EnableUrl));
        Assert.Null(state.Off(GoogleApis.Tasks));

        // either reason is enough, and the number is also read from the message
        var (old, _) = await CallAsync(Refusal("""{"error":{"message":"Drive API has not been used in project 42 before","errors":[{"reason":"accessNotConfigured"}]}}"""));
        Assert.Equal("42", old.Off(GoogleApis.Drive)!.ProjectNumber);
        var (rpc, _) = await CallAsync(Refusal("""{"error":{"details":[{"reason":"SERVICE_DISABLED"}]}}"""));
        Assert.Null(rpc.Off(GoogleApis.Drive)!.ProjectNumber);
    }

    [Theory]
    [InlineData("projects/12&project=9", "used in project abc before")]
    [InlineData("projects/123456789012345678901", "used in project 123456789012345678901 before")]
    [InlineData("https://evil.example/projects/1", "used in project 1evil before")]
    public async Task A_hostile_project_number_and_service_name_reach_no_address(string consumer, string message)
    {
        var body = "{\"error\":{\"message\":\"" + message + "\",\"details\":[{\"reason\":\"SERVICE_DISABLED\",\"metadata\":{\"consumer\":\"" + consumer + "\",\"service\":\"evil.example/?x=\"}}]}}";
        var (state, _) = await CallAsync(Refusal(body));
        Assert.Equal("https://console.cloud.google.com/apis/library/drive.googleapis.com", state.Off(GoogleApis.Drive)!.EnableUrl);
    }

    [Theory]
    [InlineData("{\"error\":{\"errors\":[{\"reason\":\"rateLimitExceeded\"}]}}")]
    [InlineData("{\"error\":\"accessNotConfigured\"}")]
    [InlineData("[{\"error\":{}}]")]
    [InlineData("not json accessNotConfigured")]
    [InlineData("{\"error\":{\"errors\":\"accessNotConfigured\",\"details\":[1,null,{\"reason\":7}]}}")]
    public async Task Another_answer_says_nothing(string body)
    {
        var (state, read) = await CallAsync(Refusal(body));
        Assert.Null(state.Off(GoogleApis.Drive));
        Assert.Equal(body, read);
    }

    [Fact]
    public async Task A_huge_body_a_wrong_type_another_status_and_another_host_are_left_alone()
    {
        var huge = Disabled + new string(' ', 40_000);
        var (state, read) = await CallAsync(Refusal(huge));
        Assert.Null(state.Off(GoogleApis.Drive));
        Assert.Equal(huge, read);

        // without a length: read up to the limit, and the caller still gets every byte
        var bytes = Encoding.UTF8.GetBytes(huge);
        var unsized = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StreamContent(new Unseekable(bytes)) };
        unsized.Content.Headers.ContentType = new("application/json");
        Assert.Null(unsized.Content.Headers.ContentLength);
        (state, read) = await CallAsync(unsized);
        Assert.Null(state.Off(GoogleApis.Drive));
        Assert.Equal(huge, read);

        foreach (var (answer, address) in new[]
        {
            (Refusal(Disabled, type: "text/html"), Drive),
            (Refusal(Disabled, HttpStatusCode.Unauthorized), Drive),
            (Refusal(Disabled), "https://example.com/drive/v3/about"),
        })
        {
            (state, _) = await CallAsync(answer, address);
            Assert.All(GoogleApis.All, api => Assert.Null(state.Off(api)));
        }
    }

    [Fact]
    public async Task The_next_good_answer_of_the_same_API_forgets_it()
    {
        var (state, _) = await CallAsync(Refusal(Disabled));
        await CallAsync(new HttpResponseMessage(HttpStatusCode.OK), "https://tasks.googleapis.com/tasks/v1/x", state);
        Assert.NotNull(state.Off(GoogleApis.Drive));
        await CallAsync(new HttpResponseMessage(HttpStatusCode.OK), Drive, state);
        Assert.Null(state.Off(GoogleApis.Drive));
    }

    private sealed class Unseekable(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
