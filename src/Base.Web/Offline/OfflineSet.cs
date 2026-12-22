using Base.Core;
using Base.Service;
using Base.Ui;

namespace Base.Web;

/// <summary>The kind of an offline set. Only <see cref="List"/> (a list with actions) is built; the two others have their place in the contract and stop the start.</summary>
public enum OfflineKind { List, Copy, Files }

/// <summary>One action a person may do without a network: its name (lower-case letters, digits, dashes) and the service that does it, a <c>Service&lt;OfflineInput&lt;T&gt;, OfflineAnswer&gt;</c> that writes.</summary>
public sealed record OfflineAction(string Name, Type Service);

/// <summary>
/// A list an app lets a person open, tick and add to without a network (decision 908, SEC-08). Base alone keeps the copy on the device, queues the actions and sends each of them exactly once later; the app says what the list is.
/// At most <see cref="MostSets"/> per app, each within the limits of this record; a set may only be smaller. Never money, mail, health, server administration or the AI: nothing sensitive goes on a device.
/// </summary>
/// <param name="Name">A short key, lower-case letters, digits and dashes: it is in the addresses (<c>/api/offline/&lt;name&gt;</c>) and on the device.</param>
/// <param name="Page">The address of the page that shows the list: a plain path. It is the one address the worker answers without a network.</param>
/// <param name="TitleKey">The title of the page (a text key), shown by the shell.</param>
/// <param name="Read">The service that reads the rows: <c>Service&lt;None, IReadOnlyList&lt;OfflineRow&gt;&gt;</c>, a read. A person who may no longer read it loses the copy at the next contact.</param>
public sealed record OfflineSet(string Name, string Page, string TitleKey, Type Read)
{
    public const int MostSets = 3, MostActions = 8, MostRows = 500, MostRowBytes = 2048, MostDays = 7, MostFields = 8;

    public OfflineKind Kind { get; init; } = OfflineKind.List;

    public IReadOnlyList<OfflineAction> Actions { get; init; } = [];

    /// <summary>How many days a copy is kept without a new visit, 1 to 7.</summary>
    public int Days { get; init; } = MostDays;

    public int MaxRows { get; init; } = MostRows;

    /// <summary>The most bytes of one row as JSON; a larger row is left out.</summary>
    public int RowBytes { get; init; } = MostRowBytes;

    /// <summary>The names of the app's own fields a row may carry (<see cref="OfflineRow.Fields"/>); others are taken off.</summary>
    public IReadOnlyList<string> Fields { get; init; } = [];

    /// <summary>The markup of the list, online (with rows) and in the shell (without). The default is the ready list <see cref="OfflineList"/>; an app that shows its rows its own way writes a component that uses its own script.</summary>
    public Func<OfflineView, IComponent> View { get; init; } = static v => new OfflineList(v);
}

/// <summary>The check of the declarations at start: a wrong one stops the start with a sentence that says what is wrong.</summary>
internal static class OfflineRules
{
    /// <summary>What can be seen without the services.</summary>
    public static void Check(BaseAppOptions options)
    {
        var sets = options.Offline;
        if (sets.Count == 0) return;
        if (sets.Count > OfflineSet.MostSets) throw new InvalidOperationException($"An app declares at most {OfflineSet.MostSets} offline sets, not {sets.Count}.");
        if (!options.Installable) throw new InvalidOperationException("An offline set needs the app's worker: BaseAppOptions.Installable is false.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        var pages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in sets)
        {
            var who = $"The offline set '{s.Name}'";
            if (!IsName(s.Name)) throw new InvalidOperationException($"{who}: the name is 1 to 30 lower-case letters, digits and dashes, starting with a letter.");
            if (!names.Add(s.Name)) throw new InvalidOperationException($"{who} is declared twice.");
            if (s.Kind != OfflineKind.List) throw new InvalidOperationException($"{who}: only the kind List is built; {s.Kind} has its place in the contract and no code yet.");
            if (s.Page is not { Length: > 0 and <= 200 } page || page[0] != '/' || (page.Length > 1 && page.EndsWith('/')) || page.Contains("//") || page.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_')))
                throw new InvalidOperationException($"{who}: the page is a plain path of this server without a route value or a query.");
            if (!pages.Add(s.Page)) throw new InvalidOperationException($"{who}: the page {s.Page} belongs to another set.");
            if (s.Days is < 1 or > OfflineSet.MostDays) throw new InvalidOperationException($"{who}: Days is 1 to {OfflineSet.MostDays}.");
            if (s.MaxRows is < 1 or > OfflineSet.MostRows) throw new InvalidOperationException($"{who}: MaxRows is 1 to {OfflineSet.MostRows}.");
            if (s.RowBytes is < 100 or > OfflineSet.MostRowBytes) throw new InvalidOperationException($"{who}: RowBytes is 100 to {OfflineSet.MostRowBytes}.");
            if (s.Fields.Count > OfflineSet.MostFields || s.Fields.Any(f => !IsName(f)) || s.Fields.Distinct(StringComparer.Ordinal).Count() != s.Fields.Count)
                throw new InvalidOperationException($"{who}: Fields are at most {OfflineSet.MostFields} different names of lower-case letters, digits and dashes.");
            if (s.Actions.Count > OfflineSet.MostActions || s.Actions.Any(a => !IsName(a.Name)) || s.Actions.Select(a => a.Name).Distinct(StringComparer.Ordinal).Count() != s.Actions.Count)
                throw new InvalidOperationException($"{who}: at most {OfflineSet.MostActions} actions, each with a name of its own (lower-case letters, digits, dashes).");
        }
    }

    private static bool IsName(string? name) => name is { Length: > 0 and <= 30 } && char.IsAsciiLetterLower(name[0]) && name.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');

    /// <summary>
    /// Why a service may not be the read or an action of an offline set, or null when it may. What deletes, is dangerous or critical, goes outside or handles something sensitive is never done later from a device.
    /// </summary>
    public static string? Refusal(Type service, ServiceInfo info, bool action)
    {
        if (info.Area is not (Area.User or Area.Admin)) return $"its area is {info.Area}: an offline set is for a signed-in person";
        if (info.StepUp is not null) return "it has a step-up: a confirmation cannot happen later on a device";
        if (info.Secret) return "it is marked Secret: nothing sensitive goes on a device";
        if (info.Transient) return "it is marked Transient (its answer is only for the moment): nothing sensitive goes on a device";
        if (!action) return info.Op == Op.Read ? null : "the rows are read by an Op.Read service";
        if (info.Op != Op.Write) return "an action is an Op.Write service (an Execute service may reach outside and cannot be counted once)";
        if (info.Danger >= Danger.Dangerous) return $"its danger is {info.Danger}";
        if (info.Restore is not null) return "it names a restore: it deletes";
        if (info.NoUndo) return "it says NoUndo: it cannot be taken back";
        if (info.GoesOut == true) return "it says GoesOut: what goes outside is never done later from a device";
        if (service.Name.StartsWith("Delete", StringComparison.Ordinal) || service.Name.StartsWith("Purge", StringComparison.Ordinal) || service.Name.StartsWith("Trash", StringComparison.Ordinal) || service.Name.StartsWith("Erase", StringComparison.Ordinal))
            return "it deletes (its name says so)";
        return null;
    }
}
