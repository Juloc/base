// Made from the base (templates/app/tests/TestDbGuard.cs, base {{BASE_VERSION}}): the guard of the database tests (TEST-01).
// Move it into the app's test project when it has one, and call it where a test asks for its database:
//     var admin = TestDbGuard.Require("{{NS_UPPER}}_TEST_DB");
// On a developer's machine a missing database skips the database tests (scripts/test.sh starts one); in CI (CI=true, which every CI sets)
// it fails them, so a workflow without its database can never pass by skipping what protects.
namespace {{NS}}.Tests;

internal static class TestDbGuard
{
    /// <summary>The connection string in <paramref name="variable"/>; skips the test without one, or fails it in CI.</summary>
    public static string Require(string variable)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(value) && InCi(Environment.GetEnvironmentVariable("CI")))
            Assert.Fail($"{variable} is not set, and in CI a database test never skips (TEST-01).");
        Assert.SkipWhen(string.IsNullOrEmpty(value), $"{variable} is not set (use scripts/test.sh)");
        return value!;
    }

    public static bool InCi(string? ci) => string.Equals(ci, "true", StringComparison.OrdinalIgnoreCase) || ci == "1";
}
