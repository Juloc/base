using System.Security.Cryptography;
using System.Text;
using Base.Data;
using Base.Service;
using Base.Ui;
using Microsoft.Extensions.Logging;

namespace Skeleton;

/// <summary>The stand-in for the accounts of step 3: the session is a row whose key is the SHA-256 of the cookie's value. No password anywhere.</summary>
public sealed class StubCallerReader : ICallerReader
{
    public async ValueTask<Caller?> ReadAsync(SqlScope sql, string sessionToken, CancellationToken ct)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sessionToken));
        var rows = await sql.QueryAsync("select user_id, role, name, language from sk_sessions where token_hash = $1",
            static r => new Caller(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3)), ct, hash);
        return rows.Count == 1 ? rows[0] : null;
    }
}

public static class SkeletonHost
{
    /// <summary>The app's one table from role to permissions (the role "admin" has every one).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Roles = new Dictionary<string, string[]>
    {
        ["member"] = ["items.read"],
        ["viewer"] = [],
    };

    public static MigrationSet Migrations => MigrationSet.FromAssembly(typeof(SkeletonHost).Assembly, "skeleton");

    /// <summary>Makes the app. The connection string comes from the setting BASE_DB. <paramref name="configure"/> lets a test change the host (for example the test server).</summary>
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        configure?.Invoke(builder);
        var connection = builder.Configuration["BASE_DB"] ?? throw new InvalidOperationException("BASE_DB (the connection string) is not set.");
        var data = Database.CreatePair(connection);
        var assembly = typeof(SkeletonHost).Assembly;
        builder.Services.AddSingleton(data);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddServices<StubCallerReader>(Roles, assembly);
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
        await Database.MigrateWithRetryAsync(new Migrator(app.Services.GetRequiredService<DataSources>().Write, [Migrations]), log);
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
