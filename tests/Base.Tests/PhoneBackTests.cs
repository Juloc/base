namespace Base.Tests;

/// <summary>The order of the phone's Back (decision 851): panel, editing, open apps, a page of the app, home. One pure function (<c>PhoneBack.js</c>), so it runs in node like the other pure parts of the desk.</summary>
public class PhoneBackTests
{
    [Fact]
    public async Task One_press_of_back_is_one_step_in_the_order_panel_edit_cards_page_home()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-phone-back-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "DeskFrame", "PhoneBack.js"), Path.Combine(dir.FullName, "PhoneBack.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "phone-back.test.mjs"), Path.Combine(dir.FullName, "phone-back.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "phone-back.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
