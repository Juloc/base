using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Base.Desktop;

/// <summary>Serves bundled assets and an app's local API to one desktop session.</summary>
public sealed class DesktopServer : IAsyncDisposable
{
    private readonly WebApplication app;
    public Uri Address { get; }

    private DesktopServer(WebApplication app, Uri address)
    {
        this.app = app;
        Address = address;
    }

    public static async Task<DesktopServer> StartAsync(string assets, Action<WebApplication> map)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 64 * 1024; // SEC-04
            options.Listen(IPAddress.Loopback, 0);
        });

        var app = builder.Build();
        var sessionPath = new PathString("/" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        var files = new PhysicalFileProvider(assets);
        app.Lifetime.ApplicationStopped.Register(files.Dispose);

        app.Use(async (ctx, next) =>
        {
            var request = ctx.Request;
            var headers = ctx.Response.Headers;
            headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            headers.CacheControl = "no-store";

            if (request.Host.Host != "127.0.0.1" || request.Host.Port != ctx.Connection.LocalPort)
            {
                ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            // Base's shell references the public brand image at this absolute path.
            if (request.Path == "/icon.svg" && (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)))
            {
                await next(ctx);
                return;
            }

            if (!request.Path.StartsWithSegments(sessionPath, StringComparison.Ordinal, out var remaining))
            {
                ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            var origin = "http://" + request.Host.Value;
            if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) &&
                (request.Headers.Origin != origin || request.Headers["X-Base"] != "1"))
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                await ctx.Response.WriteAsJsonAsync(new { error = "forbidden", message = "This action requires the local desktop page." });
                return;
            }

            request.PathBase = sessionPath;
            request.Path = remaining;
            await next(ctx);
        });

        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files, RedirectToAppendTrailingSlash = false });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
        app.UseRouting();
        map(app);
        try
        {
            await app.StartAsync();
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            return new DesktopServer(app, new Uri(address + sessionPath.Value + "/"));
        }
        catch
        {
            files.Dispose();
            await app.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await app.StopAsync(timeout.Token);
        await app.DisposeAsync();
    }
}
