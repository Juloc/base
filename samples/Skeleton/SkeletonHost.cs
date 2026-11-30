using Base.Accounts;
using Base.Data;
using Base.Service;
using Base.Ui;
using Microsoft.Extensions.Logging;

namespace Skeleton;

public static class SkeletonHost
{
    /// <summary>The app's one table from role to permissions (the role "admin" has every one).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Roles = new Dictionary<string, string[]>
    {
        ["member"] = ["items.read", "items.write"],
        ["viewer"] = ["items.read"],
    };

    public const string AppIdValue = "skeleton";

    public static MigrationSet Migrations => MigrationSet.FromAssembly(typeof(SkeletonHost).Assembly, "skeleton");

    /// <summary>The migration sets the skeleton runs on, in order: the accounts, the settings of the base, its own. Step 3 brings the accounts in as services.</summary>
    public static IReadOnlyList<MigrationSet> AllMigrations => [AccountsModule.Migrations, Base.Web.BaseApp.Migrations, Migrations];

    /// <summary>Makes the app. The connection string comes from the setting BASE_DB. <paramref name="configure"/> lets a test change the host (for example the test server).</summary>
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        configure?.Invoke(builder);
        var connection = builder.Configuration["BASE_DB"] ?? throw new InvalidOperationException("BASE_DB (the connection string) is not set.");
        var data = Database.CreatePair(connection);
        var assembly = typeof(SkeletonHost).Assembly;
        builder.Services.AddSingleton(data);
        builder.Services.AddSingleton(data.Write);
        builder.Services.AddSingleton<SessionStore>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddServices<SessionAccess>(AppIdValue, Roles, assembly);
        builder.Services.AddUi(assembly);
        var app = builder.Build();
        app.UseResponseCompression();
        app.MapPages(assembly);
        return app;
    }

    /// <summary>Brings the schema up to date, then starts.</summary>
    public static async Task StartAsync(WebApplication app)
    {
        var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Skeleton");
        await Database.MigrateWithRetryAsync(new Migrator(app.Services.GetRequiredService<DataSources>().Write, AllMigrations), log);
        await app.StartAsync();
    }
}

public static class SkeletonProgram
{
    public static async Task Main(string[] args)
    {
        var app = SkeletonHost.Build(args);
        await SkeletonHost.StartAsync(app);
        await app.WaitForShutdownAsync();
    }
}
