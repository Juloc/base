using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Base.Core;
using Base.Service;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Base.Ui;

/// <summary>The texts of every language, read once at start.</summary>
public sealed class TextCatalog(IReadOnlyDictionary<string, TextSet> sets)
{
    public TextSet For(string? language) => language is not null && sets.TryGetValue(language, out var s) ? s : sets[Texts.Default];
}

public static class PageHost
{
    /// <summary>
    /// Registers what pages need: the texts and the files of the base and of the app (read and compressed once, now), and the compression of
    /// pages (Brotli at the fastest level, else gzip). Services come from <c>AddServices</c> of Base.Service.
    /// </summary>
    public static IServiceCollection AddUi(this IServiceCollection services, params Assembly[] appAssemblies)
    {
        Assembly[] all = [typeof(Page).Assembly, .. appAssemblies];
        services.AddSingleton(new TextCatalog(Texts.Load(all)));
        services.AddSingleton(new Assets(all));
        services.AddResponseCompression(o =>
        {
            o.Providers.Add<BrotliCompressionProvider>();
            o.Providers.Add<GzipCompressionProvider>();
        });
        services.Configure<BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
        services.Configure<GzipCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
        return services;
    }

    /// <summary>Maps every class with <see cref="PageAttribute"/> as a plain endpoint (no MVC, no Razor), and the files under the build id.</summary>
    public static IEndpointRouteBuilder MapPages(this IEndpointRouteBuilder endpoints, params Assembly[] assemblies)
    {
        var sp = endpoints.ServiceProvider;
        sp.VerifyServices();
        var assets = sp.GetRequiredService<Assets>();
        assets.Map(endpoints);
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Base.Ui.Pages");
        var texts = sp.GetRequiredService<TextCatalog>();
        foreach (var type in assemblies.SelectMany(a => a.GetTypes()).Where(t => !t.IsAbstract && t.IsAssignableTo(typeof(Page))))
        {
            var info = type.GetCustomAttribute<PageAttribute>() ?? throw new InvalidOperationException($"The page {type.Name} has no [Page(route, permission)].");
            var runner = new PageRunner(type, info, type.GetCustomAttribute<BudgetAttribute>() ?? new BudgetAttribute(), assets, texts, log);
            endpoints.MapGet(info.Route, runner.RunAsync).ExcludeFromDescription();
        }
        return endpoints;
    }
}

/// <summary>The steps of one request for one page. Made once per page at start; holds nothing of a request.</summary>
internal sealed class PageRunner(Type type, PageAttribute info, BudgetAttribute budget, Assets assets, TextCatalog texts, ILogger log)
{
    private readonly ObjectFactory _make = ActivatorUtilities.CreateFactory(type, Type.EmptyTypes);

    private static double Ms(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMilliseconds;

    public async Task RunAsync(HttpContext ctx)
    {
        var t0 = Stopwatch.GetTimestamp();
        var ct = ctx.RequestAborted;
        var scope = ctx.RequestServices.GetRequiredService<RequestScope>();

        // the shell: the caller, one trip; then the permission, in memory
        var caller = await scope.ResolveCallerAsync(ctx.Request.Cookies[SessionCookieName.Value], ct);
        if (caller is null) { await Plain(ctx, Error.Unauthorized()); return; }
        if (!scope.Allows(info.Permission)) { await Plain(ctx, Error.Forbidden()); return; }
        var t1 = Stopwatch.GetTimestamp();

        // load: all data, before the first byte is written
        var page = (Page)_make(ctx.RequestServices, null);
        var pc = new PageContext(scope, caller, ctx.Request, ct);
        await page.Load(pc);
        if (pc.Error is { } failed) { await Plain(ctx, failed); return; }
        var t2 = Stopwatch.GetTimestamp();

        // render: the body into a pooled buffer, then the head (it knows the title), then one write
        var set = texts.For(caller.Language);
        var body = new PageBody();
        page.Define(body);
        using var content = new PooledBuffer(16 * 1024);
        using var head = new PooledBuffer(1024);
        var b = new Html(content, set);
        b.Open(Tag.Body);
        b.Open(Tag.Main); b.Class("page"u8);
        foreach (var c in body.Children) c.Write(ref b);
        b.Close(Tag.Main);
        b.Close(Tag.Body);
        b.Close(Tag.Html);
        WriteHead(new Html(head, set), body.TitleKey, set);
        var t3 = Stopwatch.GetTimestamp();

        var bytes = head.WrittenCount + content.WrittenCount;
        var response = ctx.Response;
        response.ContentType = "text/html; charset=utf-8";
        response.Headers.CacheControl = "no-store";
        response.Headers["Server-Timing"] = string.Create(CultureInfo.InvariantCulture,
            $"shell;dur={Ms(t0, t1):0.0}, data;dur={Ms(t1, t2):0.0}, render;dur={Ms(t2, t3):0.0}, total;dur={Ms(t0, t3):0.0}");
        response.Headers["X-Base-Counts"] = string.Create(CultureInfo.InvariantCulture,
            $"calls={scope.ServiceCalls}, trips={scope.Trips}, statements={scope.Statements}, bytes={bytes}");
        response.ContentLength = bytes;
        CheckBudget(scope, bytes);

        var writer = response.BodyWriter;
        writer.Write(head.WrittenSpan);
        writer.Write(content.WrittenSpan);
        await writer.FlushAsync(ct);
    }

    private void WriteHead(Html h, string? titleKey, TextSet set)
    {
        h.Raw("<!doctype html>"u8);
        h.Open(Tag.Html); h.Set(Attr.Lang, set.Language);
        h.Open(Tag.Head);
        h.Open(Tag.Meta); h.Set(Attr.Charset, "utf-8");
        h.Open(Tag.Meta); h.Set(Attr.NameOf, "viewport"); h.Set(Attr.Content, "width=device-width, initial-scale=1");
        if (titleKey is not null) { h.Open(Tag.Title); h.T(titleKey); h.Close(Tag.Title); }
        foreach (var file in (ReadOnlySpan<string>)["tokens.css", "base.css"])
        {
            h.Open(Tag.Link); h.Set(Attr.Rel, "stylesheet"); h.Set(Attr.Href, assets.Url(file));
        }
        h.Close(Tag.Head);
    }

    private void CheckBudget(RequestScope scope, int bytes)
    {
        if (scope.ServiceCalls <= budget.Calls && scope.Trips <= budget.Trips && bytes <= budget.Kb * 1000) return;
        log.LogWarning("Page {Route} is over its budget: calls {Calls}/{MaxCalls}, trips {Trips}/{MaxTrips}, bytes {Bytes}/{MaxBytes}",
            info.Route, scope.ServiceCalls, budget.Calls, scope.Trips, budget.Trips, bytes, budget.Kb * 1000);
    }

    private static Task Plain(HttpContext ctx, Error error)
    {
        ctx.Response.StatusCode = error.Status;
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        return ctx.Response.WriteAsync($"{error.Status} {error.Message}", ctx.RequestAborted);
    }
}
