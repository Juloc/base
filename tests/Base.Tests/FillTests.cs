using StartApp;

namespace Base.Tests;

/// <summary>PageBody.Fill() (decision 622): the class is written on the shell by the server, so the page fills the window without script (PAGE-01).</summary>
public class FillTests
{
    [Fact]
    public async Task Fill_writes_the_class_on_the_shell_on_the_server_and_a_page_without_it_has_none()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var person = await kit.AddPersonAsync("Test Person", "member", "en");
        var ct = TestContext.Current.CancellationToken;

        var filled = await (await kit.Client.SendAsync(kit.Get("/base/catalog/fill", person.Token), ct)).Content.ReadAsStringAsync(ct);
        Assert.Contains("<div class=\"shell fill\"", filled);
        Assert.Contains("id=\"fill-demo\"", filled);
        var plain = await (await kit.Client.SendAsync(kit.Get("/base/catalog?only=card", person.Token), ct)).Content.ReadAsStringAsync(ct);
        Assert.DoesNotContain("<div class=\"shell fill", plain);
    }
}
