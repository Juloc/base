namespace Base.Tests;

/// <summary>The marks at the right of the phone's status bar (decision 852): battery and connection, only from what the device tells. One pure function (<c>PhoneStatus.js</c>), so it runs in node like the other pure parts of the desk.</summary>
public class PhoneStatusTests
{
    [Fact]
    public async Task The_status_marks_show_only_what_the_device_tells_and_a_low_battery_unless_it_charges()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-phone-status-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "DeskFrame", "PhoneStatus.js"), Path.Combine(dir.FullName, "PhoneStatus.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "phone-status.test.mjs"), Path.Combine(dir.FullName, "phone-status.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "phone-status.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
