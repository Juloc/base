namespace Base.Tests;

/// <summary>The pure part of a program's "look again" (decision 1138, <c>LookSync.js</c>), run in node.</summary>
public sealed class LookSyncTests
{
    [Fact]
    public Task A_program_loads_again_only_for_a_change_and_never_over_something_unsaved() => NodeRun.Test("look-sync.test.mjs", TestContext.Current.CancellationToken, "LookSync.js");
}
