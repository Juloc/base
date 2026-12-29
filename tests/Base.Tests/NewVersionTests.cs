using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>An open page notices a new version (decision 1146): every answer that is not kept for good says which build gave it.</summary>
public class NewVersionTests
{
    [Fact]
    public async Task A_page_and_what_it_asks_name_the_build_and_a_hashed_file_does_not()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var app = await StartAppKit.StartAsync(db);
        var page = await app.VisitAsync("/sign-in", null);
        var mark = Assert.Single(page.Response.Headers.GetValues("Server-Timing"), v => v.StartsWith("build;", StringComparison.Ordinal) || v.Contains(" build;", StringComparison.Ordinal));
        Assert.Matches("build;desc=\"[0-9a-f]{12}\"", mark);
        var health = await app.VisitAsync("/api/health", null);
        Assert.Contains("build;desc=", string.Join(',', health.Response.Headers.GetValues("Server-Timing")));
        var script = app.App.Services.GetRequiredService<Base.Ui.Assets>().Url("kit.js");
        var file = await app.VisitAsync(script, null);
        Assert.Equal(System.Net.HttpStatusCode.OK, file.Response.StatusCode);
        Assert.False(file.Response.Headers.Contains("Server-Timing"), file.Response.Headers.ToString());
    }
}
