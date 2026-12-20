using System.Net;
using System.Text;
using Base.Accounts;
using Base.Core;
using Base.Service;
using Base.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// The guided client setup of an outside provider: the strict reader of Google's client file, the service that stores it (an administrator only, a fresh proof as for the hand-entered client), the guide page, the upload,
/// the ready step of the guided setup and the warning when the file's return addresses lack this app's callback. Throwaway values only.
/// </summary>
public class OutsideGuideTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Id = "guide-test-1234567890abcdef.apps.googleusercontent.com";
    private const string Secret = "GOCSPX-guide-test-only-0001";
    private const string Callback = "http://localhost/outside/google/callback";
    private const string Tasks = "https://www.googleapis.com/auth/tasks";

    private static string Good(string uris = $"[\"{Callback}\"]") => $$$"""{"web":{"client_id":"{{{Id}}}","project_id":"p","client_secret":"{{{Secret}}}","redirect_uris":{{{uris}}}}}""";

    private sealed class World : IAsyncDisposable
    {
        public required TestDb Db;
        public required StartAppKit Kit;
        public required TestPerson Anna, Ben;

        public static async Task<World> CreateAsync(IReadOnlyList<SetupStep>? setup = null, string[]? scopes = null)
        {
            var db = await TestDb.CreateAsync(migrate: false);
            var kit = await StartAppKit.StartAsync(db, options: o => o with
            {
                Outside = new OutsideOptions([OutsideProviders.Google(scopes ?? [Tasks], "/settings/google", (_, _) => Task.FromResult<OutsideIdentity?>(null), "items.write")]),
                Setup = setup ?? o.Setup,
            });
            return new World { Db = db, Kit = kit, Anna = await kit.AddPersonAsync("anna", "admin"), Ben = await kit.AddPersonAsync("ben", "member") };
        }

        public T Svc<T>() where T : class => Kit.App.Services.GetRequiredService<T>();

        /// <summary>A service as a person's request calls it; <paramref name="press"/> false leaves out the press of the confirming button (AUTH-15).</summary>
        public async Task<Result<TOut>> RunAsync<TIn, TOut>(TestPerson who, Service<TIn, TOut> service, TIn input, bool press = true)
        {
            await using var scope = Kit.App.Services.CreateAsyncScope();
            var rs = scope.ServiceProvider.GetRequiredService<RequestScope>();
            rs.Enter();
            rs.SetClient(new ClientInfo(TestAccounts.Ip, "test agent"));
            await rs.ResolveCallerAsync(who.Token, Ct);
            if (press && service.Info.StepUp is { } purpose) rs.ConfirmByButton(purpose);
            return await rs.Run(service, input, Ct);
        }

        public Task<Result<None>> SaveFileAsync(TestPerson who, string content, string name = "client.json", bool press = true) =>
            RunAsync(who, Svc<SaveOutsideClientFile>(), new OutsideClientFileInput("google", name, content), press);

        public Task<OutsideClientRow?> StoredAsync() => Svc<OutsideStore>().GetClientAsync("google", Ct);

        public async ValueTask DisposeAsync() { await Kit.DisposeAsync(); await Db.DisposeAsync(); }
    }

    [Theory]
    [InlineData("""{"web":{"client_id":"a","client_secret":"b"}}""", true)]
    [InlineData("""{"web":{"client_id":"a","client_secret":"b","redirect_uris":["https://x.example.com/cb"]}}""", true)]
    [InlineData("""{"web":{"client_id":"a","client_secret":"b"}} trailing""", false)]
    [InlineData("""{"web":{"client_id":"a","client_secret":"b"} /* comment */}""", false)]
    [InlineData("""{"web":{"client_id":"a","client_secret":"b","redirect_uris":[1]}}""", false)]
    [InlineData("""{"web":{"client_id":"a","client_secret":"b","redirect_uris":["http://evil.example.com/cb"]}}""", false)]
    [InlineData("""{"web":{"client_id":"a","client_secret":"b","redirect_uris":["http://localhost:8080/outside/google/callback"]}}""", true)]
    [InlineData("""{"web":{"client_id":"a","client_secret":"b","redirect_uris":["ftp://x.example.com/cb"]}}""", false)]
    [InlineData("""{"installed":{"client_id":"a","client_secret":"b"}}""", false)]                                  // a desktop client is not a web client
    [InlineData("""{"web":{"client_id":"a b","client_secret":"b"}}""", false)]
    [InlineData("""{"web":{"client_id":"a"}}""", false)]
    [InlineData("""{"a":{"a":{"a":{"a":{"a":{"a":{"a":{"a":{"a":{"web":{}}}}}}}}}}}""", false)]                // deeper than the file is
    public void The_reader_takes_only_what_it_needs(string json, bool ok) =>
        Assert.Equal(ok, OutsideClientFile.Parse(Encoding.UTF8.GetBytes(json)).Content is not null);

    [Fact]
    public void The_reader_refuses_a_file_over_the_cap_an_empty_one_and_a_name_that_is_not_json_and_keeps_only_three_fields()
    {
        Assert.Equal("outside.file_too_big", OutsideClientFile.Parse(new byte[OutsideClientFile.MaxBytes + 1]).Error);
        Assert.Equal("outside.file_missing", OutsideClientFile.Parse([]).Error);
        Assert.Equal("outside.file_json", OutsideClientFile.Parse("[1]"u8).Error);
        Assert.Equal("outside.file_fields", OutsideClientFile.Parse("""{"web":{}}"""u8).Error);
        Assert.Null(OutsideClientFile.RefuseName("client_secret_1.JSON"));
        Assert.Equal("outside.file_type", OutsideClientFile.RefuseName("client.txt"));
        Assert.Equal("outside.file_type", OutsideClientFile.RefuseName(null));
        var (content, _) = OutsideClientFile.Parse(Encoding.UTF8.GetBytes(Good()));
        Assert.Equal((Id, Secret), (content!.ClientId, content.ClientSecret));
        Assert.Equal([Callback], content.RedirectUris);
    }

    [Fact]
    public void The_callback_is_held_by_an_address_as_written_without_regard_to_case_or_a_last_slash_and_the_id_is_shortened()
    {
        Assert.True(OutsideClientFile.HoldsCallback(["https://other.example.com/x", "HTTPS://App.Example.com/outside/google/callback/"], "https://app.example.com/outside/google/callback"));
        Assert.False(OutsideClientFile.HoldsCallback(["https://app.example.com/outside/google/callback2", "http://app.example.com/other"], "https://app.example.com/outside/google/callback"));
        Assert.False(OutsideClientFile.HoldsCallback([], "https://app.example.com/outside/google/callback"));
        Assert.Equal("guid…cdef.apps.googleusercontent.com", OutsideClientFile.Shorten(Id));
        Assert.Equal("short", OutsideClientFile.Shorten("short"));
    }

    [Fact]
    public async Task Only_an_administrator_with_the_press_stores_the_file_and_nothing_of_it_comes_back()
    {
        await using var w = await World.CreateAsync();
        Assert.Equal(403, (await w.SaveFileAsync(w.Ben, Good())).Error!.Status);
        Assert.Null(await w.StoredAsync());
        // without the press of the confirming button the step is refused before anything is read or written (AUTH-15)
        Assert.Equal(StepUpRule.NeededCode, (await w.SaveFileAsync(w.Anna, Good(), press: false)).Error!.Code);
        Assert.Null(await w.StoredAsync());
        Assert.True((await w.SaveFileAsync(w.Anna, Good())).Ok);
        var stored = (await w.StoredAsync())!;
        Assert.Equal((Id, Secret), (stored.ClientId, stored.ClientSecret));
        Assert.DoesNotContain(Secret, await w.Db.ScalarAsync<string>("select secret_sealed from outside_clients"));      // at rest only sealed
        Assert.Equal([Callback], await w.Db.ScalarAsync<string[]>("select redirect_uris from outside_clients"));
        // a bad name, a file too big for the cap, a web client without a secret, an unknown provider: a code, nothing stored
        Assert.Equal("outside.file_type", (await w.SaveFileAsync(w.Anna, Good(), "client.txt")).Error!.Code);
        Assert.Equal("outside.file_too_big", (await w.SaveFileAsync(w.Anna, Good() + new string(' ', OutsideClientFile.MaxBytes))).Error!.Code);
        Assert.Equal("outside.file_fields", (await w.SaveFileAsync(w.Anna, """{"web":{"client_id":"x"}}""")).Error!.Code);
        Assert.Equal("outside.unknown_provider", (await w.RunAsync(w.Anna, w.Svc<SaveOutsideClientFile>(), new OutsideClientFileInput("other", "client.json", Good()))).Error!.Code);
        Assert.Equal(Id, (await w.StoredAsync())!.ClientId);
    }

    [Fact]
    public async Task A_client_entered_by_hand_has_no_known_return_addresses_and_the_file_sets_them()
    {
        await using var w = await World.CreateAsync();
        var store = w.Svc<OutsideStore>();
        await store.SetClientAsync("google", "hand-id", "hand-secret", Ct);
        Assert.Null(await w.Db.ScalarAsync<string[]>("select redirect_uris from outside_clients"));
        Assert.True((await w.SaveFileAsync(w.Anna, Good())).Ok);
        Assert.NotNull(await w.Db.ScalarAsync<string[]>("select redirect_uris from outside_clients"));
        await store.SetClientAsync("google", "hand-id", "hand-secret", Ct);                         // by hand again: unknown again
        Assert.Null(await w.Db.ScalarAsync<string[]>("select redirect_uris from outside_clients"));
        var view = (await w.RunAsync(w.Anna, w.Svc<ReadOutsideClients>(), new None())).Value.Providers.Single();
        Assert.Null(view.RedirectUris);
        Assert.Null(view.HoldsCallback("http://localhost"));
    }
}
