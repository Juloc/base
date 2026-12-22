namespace Base.Service;

/// <summary>
/// One row of an offline set (decision 908), as the app's read service answers it. Everything in it is written as text, never as markup. The base keeps at most 500 rows of 2 KB each on the device.
/// </summary>
/// <param name="Id">The app's own id of the row, at most 200 characters; an add action gives its new row the action's <see cref="OfflineCall.Id"/>.</param>
/// <param name="Text">What the person reads.</param>
public sealed record OfflineRow(string Id, string Text)
{
    /// <summary>A second line.</summary>
    public string? Sub { get; init; }

    /// <summary>A heading the row stands under (an aisle of a shop).</summary>
    public string? Group { get; init; }

    public bool Done { get; init; }

    /// <summary>Changes whenever the row changes (a counter, a time, PostgreSQL's <c>xmin</c>); at most 100 characters. An action carries the version it was made on.</summary>
    public string Version { get; init; } = "";

    /// <summary>A short mark of the app that the action gives back unchanged (To-Do: the due date), at most 200 characters. It comes back from the device and is never proof of a right.</summary>
    public string? Mark { get; init; }

    /// <summary>A row that is not shown before this moment; the device shows it then, also without a network.</summary>
    public DateTimeOffset? DueFrom { get; init; }

    /// <summary>Small fields of the app's own, by the names the set declares.</summary>
    public IReadOnlyDictionary<string, string>? Fields { get; init; }
}

/// <summary>
/// What the base says about one action of an offline set before the app's service runs it (decision 908).
/// </summary>
/// <param name="Id">The number the device gave the action; the base runs each number once. An app may use it as its own id (the row an add makes).</param>
/// <param name="At">The moment on the device, or the arrival when <paramref name="TimeReplaced"/>.</param>
/// <param name="TimeReplaced">The device's time was older than 7 days or ahead of now, so <paramref name="At"/> is the arrival.</param>
/// <param name="Row">The row the action is about, null for an add.</param>
/// <param name="Mark">The row's <see cref="OfflineRow.Mark"/> as the device had it.</param>
/// <param name="VersionMatches">The row is still as the person saw it (or only this device's own earlier action changed it). The base never drops an action for this: the app decides.</param>
/// <param name="RowVersion">The row's version now, null when the row is gone; for a <c>where</c> clause that makes the decision atomic.</param>
public sealed record OfflineCall(Guid Id, DateTimeOffset At, bool TimeReplaced, string? Row, string? Mark, bool VersionMatches, string? RowVersion);

/// <summary>The input of the service of an action: what the base says, and the input of the action itself (at most 1 KB as JSON), which the service checks like any other input.</summary>
public sealed record OfflineInput<T>(OfflineCall Call, T Input);

/// <summary>The state of an <see cref="OfflineAnswer"/>: done, already done, or dropped (the person is told).</summary>
public enum OfflineState { Done, Already, Dropped }

/// <summary>What the app's service answers to an action: <see cref="Done"/>, <see cref="Already"/> or <see cref="Dropped"/> with a short code that is shown as the text <c>offline.why.&lt;code&gt;</c>.</summary>
public sealed record OfflineAnswer
{
    public OfflineState State { get; }
    public string? Code { get; }

    private OfflineAnswer(OfflineState state, string? code) => (State, Code) = (state, code);

    public static OfflineAnswer Done { get; } = new(OfflineState.Done, null);
    public static OfflineAnswer Already { get; } = new(OfflineState.Already, null);

    /// <summary>Not taken over, and why: <c>changed</c> and <c>gone</c> have texts in the base; an app's own code needs the text <c>offline.why.&lt;code&gt;</c>.</summary>
    public static OfflineAnswer Dropped(string code) =>
        code is { Length: > 0 and <= 40 } && code.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')
            ? new(OfflineState.Dropped, code)
            : throw new ArgumentException("A code of a dropped action is 1 to 40 lower-case letters, digits and underscores.", nameof(code));
}

/// <summary>The ready rule for a simple tick (decision 908): an action sets a state, it never toggles.</summary>
public static class OfflineTick
{
    /// <summary>
    /// What to do with a tick or an un-tick: <see cref="OfflineAnswer.Done"/> means "set it now", <see cref="OfflineAnswer.Already"/> that it is so already, and a late un-tick on a row somebody else changed since is dropped, so the newer
    /// change stays. A tick on a changed row still ticks ("in the cart" stays).
    /// </summary>
    public static OfflineAnswer Decide(bool isTicked, bool wanted, bool versionMatches) =>
        isTicked == wanted ? OfflineAnswer.Already : !wanted && !versionMatches ? OfflineAnswer.Dropped("changed") : OfflineAnswer.Done;
}
