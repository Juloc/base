using System.Text.Json.Nodes;
using Base.Core;
using Base.Service;
using Base.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using static Base.Tests.ToolDoorTests;

namespace Base.Tests;

/// <summary>A member of a tool's answer marked <c>[NotSecret]</c> (decision 1168): the digest the next call needs passes the filter of the tool door, and only there and only in that form.</summary>
public sealed class ToolNotSecretTests
{
    private const string Sha = "3f786850e387550fdab836ed7e6dc881de23001b3f786850e387550fdab836ed";

    private sealed record Step([property: NotSecret] string Digest, string Note);
    private sealed record Plan([property: NotSecret] string Digest, string Other, IReadOnlyList<Step>? Steps = null, IReadOnlyDictionary<string, Step>? ByName = null);
    private sealed record MarkedNumber([property: NotSecret] int Digest);
    private sealed record MarkedKey([property: NotSecret] string ApiKey);

    [Tool(Main = true)]
    private sealed class ShowPlan : Service<None, Plan>
    {
        public override ServiceInfo Info => new(Op.Read, "items.read");
        protected override ValueTask<Result<Plan>> Run(Call<None> c) => ValueTask.FromResult<Result<Plan>>(new Plan(Sha, Sha));
    }

    [Tool(Main = true)]
    private sealed class DropPlan : Service<None, None>
    {
        public override ServiceInfo Info => new(Op.Write, "items.write") { Danger = Danger.Dangerous, GoesOut = false, Preview = typeof(ShowPlan) };
        protected override ValueTask<Result<None>> Run(Call<None> c) => ValueTask.FromResult<Result<None>>(new None());
    }

    [Tool] private sealed class NumberTool : Service<None, MarkedNumber> { public override ServiceInfo Info => new(Op.Read, "items.read"); protected override ValueTask<Result<MarkedNumber>> Run(Call<None> c) => ValueTask.FromResult<Result<MarkedNumber>>(new MarkedNumber(1)); }
    [Tool] private sealed class KeyTool : Service<None, MarkedKey> { public override ServiceInfo Info => new(Op.Read, "items.read"); protected override ValueTask<Result<MarkedKey>> Run(Call<None> c) => ValueTask.FromResult<Result<MarkedKey>>(new MarkedKey(Sha)); }

    private static ToolCatalog Catalog(params IService[] s) =>
        ToolCatalog.Build(s, _ => new StringReader(string.Concat(s.Select(x => ToolMarks.Name(x.GetType()) + " = Does something.\n"))));

    private static JsonNode Clean(string json) => ToolAnswer.Filter(JsonNode.Parse(json), out _, Catalog(new ShowPlan()).ByName["show_plan"].Marks)!;

    [Fact]
    public void A_marked_digest_passes_and_the_same_text_anywhere_else_is_removed()
    {
        var clean = Clean($$"""
            { "digest": "{{Sha}}", "other": "{{Sha}}", "steps": [ { "digest": "{{Sha}}", "note": "{{Sha}}" } ], "byName": { "a": { "digest": "{{Sha}}", "note": "fine" } }, "nobody": { "digest": "{{Sha}}" } }
            """);
        Assert.Equal(Sha, clean["digest"]!.GetValue<string>());
        Assert.Equal(Sha, clean["steps"]![0]!["digest"]!.GetValue<string>());
        Assert.Equal(Sha, clean["byName"]!["a"]!["digest"]!.GetValue<string>());
        foreach (var gone in new[] { clean["other"], clean["steps"]![0]!["note"], clean["nobody"]!["digest"] }) Assert.Equal(ToolAnswer.Removed, gone!.GetValue<string>());
    }

    [Theory]
    [InlineData("3f786850e387550fdab836ed7e6dc881de23001b3f786850e387550fdab836ed3f786850e387550fdab836ed7e6dc881de23001b3f786850e387550fdab836edab")]          // 130 characters
    [InlineData("correct horse battery staple")]
    [InlineData("S3cr3t!")]
    [InlineData("bat_Jm4xq0u8Tn3Vz1Wk5Ye7Bd9Lc2Fh6Gs8Ra0Pi4Oe1Nu")]                  // a key of the family has the letters of base 64
    [InlineData("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.c2lnbmF0dXJl")]
    public void A_marked_member_that_holds_something_longer_or_of_another_form_is_removed(string value) =>
        Assert.Equal(ToolAnswer.Removed, Clean(new JsonObject { ["digest"] = value }.ToJsonString())["digest"]!.GetValue<string>());

    [Fact]
    public void A_mark_on_anything_but_a_text_that_may_pass_stops_the_start()
    {
        Assert.Contains("no text", Assert.Throws<InvalidOperationException>(() => Catalog(new NumberTool())).Message);
        Assert.Contains("name is one of a secret", Assert.Throws<InvalidOperationException>(() => Catalog(new KeyTool())).Message);
    }

    [Fact]
    public async Task Through_the_door_the_digest_reaches_the_model_in_an_answer_and_in_the_preview_of_a_refusal()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        var (kit, admin) = await StartAsync(db, configure: With);
        await using var disposeKit = kit;
        var (token, _) = await TokenAsync(db, admin.Id);

        var (_, failed, texts) = await CallAsync(kit, token, "show_plan");
        Assert.False(failed);
        Assert.Equal(Sha, Parse(texts[0])["digest"]!.GetValue<string>());
        Assert.Equal(ToolAnswer.Removed, Parse(texts[0])["other"]!.GetValue<string>());

        var (_, refused, shown) = await CallAsync(kit, token, "drop_plan");          // dangerous: it asks, and shows what it would do
        Assert.True(refused);
        Assert.Equal(Sha, Parse(shown[0])["preview"]!["digest"]!.GetValue<string>());
        Assert.Equal(ToolAnswer.Removed, Parse(shown[0])["preview"]!["other"]!.GetValue<string>());
    }

    private static void With(WebApplicationBuilder b)
    {
        b.Services.AddSingleton<IService>(new ShowPlan());
        b.Services.AddSingleton<IService>(new DropPlan());
        // the test's own lines: the file of the test assembly must be used up by whoever registers any of its tools
        b.Host.ConfigureContainer<IServiceCollection>((_, services) =>
        {
            services.AddSingleton(sp => ToolCatalog.Build(sp.GetServices<IService>(), assembly => assembly == typeof(ToolNotSecretTests).Assembly
                ? new StringReader("show_plan = Shows the plan (a test tool).\ndrop_plan = Drops the plan (a test tool).\n")
                : assembly.GetManifestResourceStream(ToolCatalog.ResourceName) is { } file ? new StreamReader(file) : null));
            services.AddSingleton(new Base.Ui.TextCatalog(Base.Ui.Texts.Load(["de", "en"], [typeof(Base.Ui.Page).Assembly, typeof(BaseApp).Assembly, typeof(StartApp.StartAppHost).Assembly, typeof(ToolNotSecretTests).Assembly])));
        });
    }
}
