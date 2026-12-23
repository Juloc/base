using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Base.Ui;
using Microsoft.AspNetCore.Routing;

namespace Base.Web;

/// <summary>What the worker of an app with offline sets gets besides what every worker has.</summary>
internal sealed record OfflineWorkerPart(string Lists, IReadOnlyList<string> Precache);

/// <summary>
/// The shells of the sets (decision 908): one static document per set and language, made once from the build and served under <c>/a/&lt;build id&gt;/shell/</c>, so the worker keeps it like every file under the build id (SEC-08).
/// Its name holds a mark of its content, so a changed shell is a new address and a new worker.
/// </summary>
internal sealed class OfflineShells(Assets assets, TextCatalog texts, ShellInfo shell, OfflineRegistry registry)
{
    private sealed record Made(Dictionary<string, byte[]> Files, OfflineWorkerPart? Worker);

    private Made? _made;

    private Made All => LazyInitializer.EnsureInitialized(ref _made, Make);

    public OfflineWorkerPart? Worker => All.Worker;

    private Made Make()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (registry.Sets.Count == 0) return new(files, null);
        var names = registry.Sets.Select(s => s.Set.Name).ToArray();
        var precache = new List<string>();
        var lists = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (set, _, _) in registry.Sets)
        {
            var shells = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var language in texts.Languages)
            {
                var view = new OfflineView(set.Name, set.Page, [], set.View, shell: true);
                var (document, used) = OfflineShell.Render(assets, texts.For(language), shell.AppName, shell.Look, shell.FilledIcons, names, set.TitleKey, view.Component());
                var file = $"{set.Name}.{language}.{Convert.ToHexStringLower(SHA256.HashData(document))[..12]}.html";
                files[file] = document;
                shells[language] = $"/a/{assets.BuildId}/shell/{file}";          // made here, not a file of Assets: under the build id
                precache.Add(shells[language]);
                precache.AddRange(used.Select(assets.Url));
            }
            lists[set.Page] = new { set = set.Name, days = set.Days, shells };
        }
        return new(files, new OfflineWorkerPart(JsonSerializer.Serialize(lists), precache.Distinct(StringComparer.Ordinal).ToList()));
    }

    public void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/a/{id}/shell/{file}", (HttpContext ctx, string id, string file) =>
        {
            Base.Service.SecurityHeaders.Apply(ctx);
            if (id != assets.BuildId || !All.Files.TryGetValue(file, out var document))
            {
                ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            }
            ctx.Response.ContentType = "text/html; charset=utf-8";
            ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            ctx.Response.ContentLength = document.Length;
            return ctx.Response.Body.WriteAsync(document, ctx.RequestAborted).AsTask();
        }).ExcludeFromDescription();
}
