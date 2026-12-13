using Base.Core;
using Base.Data;
using Base.Service;

namespace Base.Web;

/// <summary>
/// The person's switch "The AI may use my tools in {app}" (TOOL-02, decision 557): the person setting <c>ai.tools</c>, <c>on</c> or <c>off</c>. Without a stored value the app's default counts (<see cref="BaseAppOptions.AiToolsOffByDefault"/>). The tool door asks it for
/// every call that came through a token or the hub, never for a browser page.
/// </summary>
public static class AiToolsSwitch
{
    public const string Key = "ai.tools", On = "on", Off = "off";

    /// <summary>Whether the tools are on for the stored word (<c>on</c> or <c>off</c>; null or anything else: none stored, the app's default).</summary>
    public static bool IsOn(string? word, bool offByDefault) => word switch { On => true, Off => false, _ => !offByDefault };

    /// <summary>The person's switch, one statement on the request's read connection (for the page; the tool door has it with the caller); the person is the caller's, never an input (DATA-03).</summary>
    public static async ValueTask<bool> ReadAsync(SqlScope sql, Guid userId, bool offByDefault, CancellationToken ct)
    {
        var rows = await sql.QueryAsync("select value #>> '{}' from user_settings where user_id = $1 and key = $2", static r => r.GetString(0), ct, userId, Key);
        return IsOn(rows.Count == 1 ? rows[0] : null, offByDefault);
    }
}

/// <summary>The person's switch for the page "AI tools". A read.</summary>
[NoTool("the person's own switch for what an AI may use (TOOL-02)")]
internal sealed class ReadAiToolsSwitch(BaseAppOptions options) : Service<None, bool>
{
    public override ServiceInfo Info => new(Op.Read, Permissions.Session);

    protected override async ValueTask<Result<bool>> Run(Call<None> c) => await AiToolsSwitch.ReadAsync(c.Sql, c.UserId, options.AiToolsOffByDefault, c.Ct);
}
