using Microsoft.AspNetCore.Http;

namespace Base.Web;

/// <summary>
/// The sure sign that a navigation did not leave its page (decision 1176): a browser tells the page nothing when the answer is a file to save or a 204, so the bar of <c>Going.js</c> would run on. Such an answer to a
/// navigation carries a short-lived cookie of random bits that the script sees change. It holds nothing and opens nothing.
/// </summary>
internal static class StayedMark
{
    public const string Name = "b_stayed";

    /// <summary>A person's browser going to an address: it says so (<c>Sec-Fetch-Mode</c>), or, where it says nothing (plain http), it asks for a page.</summary>
    private static bool Navigates(HttpRequest request) =>
        request.Headers.TryGetValue("Sec-Fetch-Mode", out var mode) ? mode == "navigate" : request.Headers.Accept.ToString().Contains("text/html", StringComparison.Ordinal);

    public static void Watch(HttpContext ctx)
    {
        if (!Navigates(ctx.Request)) return;
        ctx.Response.OnStarting(static state =>
        {
            var context = (HttpContext)state;
            var response = context.Response;
            if (response.StatusCode != StatusCodes.Status204NoContent && !response.Headers.ContentDisposition.ToString().StartsWith("attachment", StringComparison.OrdinalIgnoreCase)) return Task.CompletedTask;
            var https = context.Request.IsHttps;
            // in a window of a hub of another site only a partitioned cookie with SameSite=None is kept; over plain http there is no such thing
            var options = new CookieOptions
            {
                Path = "/", MaxAge = TimeSpan.FromMinutes(1), Secure = https, SameSite = https ? SameSiteMode.None : SameSiteMode.Lax,
            };
            if (https) options.Extensions.Add("Partitioned");
            response.Cookies.Append(Name, System.Security.Cryptography.RandomNumberGenerator.GetHexString(12), options);
            return Task.CompletedTask;
        }, ctx);
    }
}
