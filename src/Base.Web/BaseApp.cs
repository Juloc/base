using Base.Data;

namespace Base.Web;

/// <summary>
/// What the four calls of an app (<see cref="BasePages"/>) share with the rest of the base: the database an app finds when nothing names one, and the numbered SQL scripts of this module.
/// </summary>
public static class BaseApp
{
    /// <summary>The database when <c>BASE_DB</c> is not set: the service <c>db</c> of the app's own stack, with the defaults of the postgres image and the
    /// password of the minimal Compose file (OPS-02). The database has no port outside the stack (OPS-01), so a fixed password here opens nothing.</summary>
    public const string DefaultConnection = "Host=db;Username=postgres;Password=app;Database=postgres";

    /// <summary>The numbered SQL scripts of this module (the settings tables, the hub, the AI).</summary>
    public static MigrationSet Migrations => MigrationSet.FromAssembly(typeof(BaseApp).Assembly, "web");
}
