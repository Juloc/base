using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>
/// The slot of the head's "⋮" that a page's script fills (<c>PageBody.HeadMenuSlot</c>, <c>HeadLines.js</c>, decision 883). No database.
/// </summary>
public class HeadMenuSlotTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly);

    private delegate void Wr(ref Html h);

    private static string Render(IComponent c, PageUses uses) => Show((ref Html h) => c.Write(ref h), uses);

    private static string Show(Wr w, PageUses uses)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], uses: uses);
        w(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void The_slot_is_written_only_when_the_page_asks_for_it_and_loads_its_script_then()
    {
        Assert.False(new PageBody().HeadSlotWanted);
        Assert.False(new PageBody().HeadMenu(MenuItem.Link("common.back", "/x")).HeadSlotWanted);
        Assert.True(new PageBody().HeadMenuSlot().HeadSlotWanted);

        // the lines a page writes for itself load no HeadLines.js
        var plain = new PageUses();
        var lines = Show((ref Html h) => Menu.Lines(ref h, [MenuItem.Link("common.back", "/x")]), plain);
        Assert.DoesNotContain("data-script-lines", lines);
        Assert.DoesNotContain("c/HeadLines.js", plain.Files);

        var asked = new PageUses();
        var slot = Show((ref Html h) => Menu.ScriptGroup(ref h), asked);
        Assert.Matches(@"^<b-headlines class=""menu-group"" data-script-lines hidden data-icons=""[^""]+""></b-headlines>$", slot);
        Assert.Contains("c/HeadLines.js", asked.Files);
    }

    [Fact]
    public void The_script_builds_lines_with_text_content_and_never_markup()
    {
        var js = Repo.Read("src", "Base.Ui", "Components", "Menu", "HeadLines.js");
        Assert.DoesNotContain("innerHTML", js);
        Assert.DoesNotContain("insertAdjacentHTML", js);
        Assert.DoesNotContain("outerHTML", js);
        Assert.DoesNotContain("fragment(", js);
    }

    [Fact]
    public async Task The_script_with_a_fake_page_keeps_a_label_with_markup_as_text_and_fires_the_event()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-headlines-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Menu", "HeadLines.js"), Path.Combine(dir.FullName, "HeadLines.js"));
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "Script", "dom.js"), Path.Combine(dir.FullName, "dom.js"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "head-lines.test.mjs"), Path.Combine(dir.FullName, "head-lines.test.mjs"));
            File.WriteAllText(Path.Combine(dir.FullName, "package.json"), "{\"type\":\"module\"}");
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "head-lines.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("Error") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
