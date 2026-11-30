using Base.Core;
using Base.Accounts;
using Base.Data;
using Base.Service;
using Base.Ui;
using Base.Web.Door;
using Base.Web.Settings;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace Base.Web;

/// <summary>Reads where a request comes from the way the 0.x endpoints did: the key of the client address (the forwarded headers already applied by <see cref="ProxyTrust"/>) and the user agent.</summary>
internal sealed class WebClientReader : IClientReader
{
    public ClientInfo Read(HttpContext ctx) =>
        new(ClientAddress.Key(ctx.Connection.RemoteIpAddress), ctx.Request.Headers.UserAgent.ToString() is { Length: > 0 } agent ? agent : null);
}

/// <summary>
/// The four calls of an app on the 1.0 pipeline (pages, services, Data/Logic/Service): <see cref="AddBasePages"/>, <see cref="StartBasePagesAsync"/>, <see cref="UseBasePages"/>,
/// <see cref="MapBasePages"/>. They stand beside the four of 0.x (<see cref="BaseApp"/>) under names that cannot be confused with them, and take over the names of the 0.x calls when
/// 0.x goes. The same settings come from outside, and only these (OPS-02, OPS-03): <c>BASE_DB</c>, <c>BASE_DB_PASSWORD_FILE</c>, <c>BASE_DATA</c>, and for tests <c>BASE_SECRET_KEY</c> and
/// <c>BASE_SETUP_CODE</c>. Not in these calls yet (later steps of 1.0): the hub, the AI, people, the settings pages, the PWA, health and about.
/// </summary>
public static class BasePages
{
    /// <summary>
    /// What the app needs to run: the two data sources (one to write with, one for reads that cannot write), the migrations, the accounts (with the secret key and the setup code
    /// exactly as 0.x makes them), the services of the base and of the app, the texts and the files of the look, proxy trust and compression. The app's own pages, services and texts are
    /// found in <see cref="BaseAppOptions.Assembly"/>.
    /// </summary>
    public static AppInfo AddBasePages(this WebApplicationBuilder builder, BaseAppOptions options)
    {
        var cfg = builder.Configuration;
        var services = builder.Services;
        builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);
        // not every request in the log (only warnings and errors of the framework); our own lines such as sign-ins stay visible
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);

        var connection = cfg["BASE_DB"] is { Length: > 0 } given ? given : BaseApp.DefaultConnection;     // the minimal Compose file sets nothing (OPS-02)
        var info = AppInfo.From(options);
        services.AddSingleton(options);
        services.AddSingleton(info);
        services.AddSingleton(_ => Database.CreatePair(connection, cfg["BASE_DB_PASSWORD_FILE"]));
        // the stores of the accounts take the plain data source: the write one. A page reads through the request's own read connection.
        services.AddSingleton<NpgsqlDataSource>(sp => sp.GetRequiredService<DataSources>().Write);
        services.AddSingleton(sp => new Migrator(sp.GetRequiredService<DataSources>().Write, [AccountsModule.Migrations, BaseApp.Migrations, .. options.Migrations], options.MigrationTable));
        services.TryAddSingleton(TimeProvider.System);   // time from one place (CODE-05); a test registers its own clock before these calls
        services.AddBaseAccounts(options.Name, SecretBox.ResolveKey(cfg["BASE_SECRET_KEY"], cfg["BASE_DATA"] ?? "data"), cfg["BASE_SETUP_CODE"], options.Roles);
        services.AddSingleton(new SettingRules([.. SettingRules.OfTheBase, .. options.Settings]));
        services.AddSingleton<SettingsStore>();
        services.AddServices<SessionAccess>(options.Id, PermissionTable(options.Roles), typeof(AccountsModule).Assembly, typeof(BasePages).Assembly, options.Assembly);
        services.AddSingleton<IClientReader, WebClientReader>();
        services.AddSingleton<ProxyTrust>();
        services.AddSingleton<DoorBrand>();
        services.AddHostedService<IdleTrim>();   // memory back after work, once the app is quiet: the hash of a sign-in needs 64 MiB (LESSONS, 0.4.7)
        services.AddUi(typeof(BasePages).Assembly, options.Assembly);
        if (options.IconPack is not ("outline" or "filled")) throw new ArgumentException($"The icon pack '{options.IconPack}' is not one of outline and filled.", nameof(options));
        // the shell: the app's name, its mark (the same drawing as at the door), the places of its menu and its icon pack; a place with an icon the base does not have stops the start
        services.AddSingleton(sp => new ShellInfo(options.Name, sp.GetRequiredService<DoorBrand>().Mark, options.Places, options.IconPack == "filled"));
        // The middleware itself believes any address, but only requests from a trusted proxy reach it at all (UseWhen in UseBasePages, ProxyTrust).
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            o.ForwardLimit = 1;
            o.KnownProxies.Clear();
            o.KnownIPNetworks.Clear();
            o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("0.0.0.0/0"));
            o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("::/0"));
        });
        return info;
    }

    /// <summary>The one table from role to permissions (SEC-03): what each role of the app names; <c>admin</c> holds every permission and names none.</summary>
    internal static IReadOnlyDictionary<string, string[]> PermissionTable(IReadOnlyList<AppRole> roles) =>
        roles.Where(r => r.Permissions is { Count: > 0 }).ToDictionary(r => r.Key, r => r.Permissions!.ToArray(), StringComparer.Ordinal);

    /// <summary>Brings the database up to date and, while there is no account, writes the setup code to the log (AUTH-09): the only place it is ever shown.</summary>
    public static async Task StartBasePagesAsync(this WebApplication app)
    {
        var log = app.Logger;
        var info = app.Services.GetRequiredService<AppInfo>();
        log.LogInformation("{Name} {Version} (base {Base})", info.Name, info.Version, info.BaseVersion);
        await Database.MigrateWithRetryAsync(app.Services.GetRequiredService<Migrator>(), log);
        if (await app.Services.GetRequiredService<AccountService>().SetupNeededAsync())
            log.LogWarning("FIRST SETUP: there is no account yet. Open the page in a browser and enter this setup code: {Code}", app.Services.GetRequiredService<SetupCode>().Value);
    }

    /// <summary>The middleware, in the order that matters: proxy headers, the error boundary, the security headers on every answer, compression. The pages guard themselves (SEC-03).</summary>
    public static void UseBasePages(this WebApplication app)
    {
        var proxies = app.Services.GetRequiredService<ProxyTrust>();
        app.UseWhen(ctx => proxies.IsTrusted(ctx.Connection.RemoteIpAddress), branch => branch.UseForwardedHeaders());
        app.UseMiddleware<PagesErrorBoundary>();
        app.UseMiddleware<UnknownAddress>();
        app.Use((ctx, next) => { Base.Service.SecurityHeaders.Apply(ctx); return next(ctx); });
        app.UseResponseCompression();
    }

    /// <summary>Maps the pages of the base (the door) and of the app, and the files under the build id.</summary>
    public static void MapBasePages(this WebApplication app) =>
        app.MapPages(typeof(BasePages).Assembly, app.Services.GetRequiredService<BaseAppOptions>().Assembly);
}

/// <summary>
/// An address that no page and no file answers (404) shows the page of the base for a browser, in the look of the others, instead of an empty answer. A request that is not for HTML, and an answer that
/// a page or a file made itself (a 404 of its own with an endpoint), stay as they are.
/// </summary>
internal sealed class UnknownAddress(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        await next(ctx);
        if (ctx.Response.StatusCode != StatusCodes.Status404NotFound || ctx.Response.HasStarted || ctx.GetEndpoint() is not null || ctx.Response.ContentLength is > 0 || !ErrorPages.Wants(ctx.Request)) return;
        await ctx.RequestServices.GetRequiredService<ErrorPages>().WriteAsync(ctx, Error.NotFound());
    }
}

/// <summary>Catches what nobody expected on a page: logs it (one line with the error) and answers with a page that says only that something went wrong, never with a stack trace or the message of the exception.</summary>
internal sealed class PagesErrorBoundary(RequestDelegate next, ILogger<PagesErrorBoundary> log)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        try { await next(ctx); }
        catch (BadHttpRequestException e) when (!ctx.Response.HasStarted)
        {
            var status = e.StatusCode == StatusCodes.Status413PayloadTooLarge ? StatusCodes.Status413PayloadTooLarge : StatusCodes.Status400BadRequest;
            await ctx.RequestServices.GetRequiredService<ErrorPages>().WriteAsync(ctx, status, 0, "The request is not valid.");
        }
        catch (Exception e) when (e is not OperationCanceledException && !ctx.Response.HasStarted)
        {
            log.LogError(e, "Unexpected error in {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
            await ctx.RequestServices.GetRequiredService<ErrorPages>().WriteAsync(ctx, StatusCodes.Status500InternalServerError, 0, "Something went wrong on the server.");
        }
    }
}
