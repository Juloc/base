using System.Text.RegularExpressions;
using Base.Ui;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>Every event the code can write into the security history has words in every language; the history never shows a code (I18N-01).</summary>
public class AuditTextTests
{
    private static string Source([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src"));

    [Fact]
    public void Every_event_the_code_can_write_has_a_text()
    {
        var events = new HashSet<string>(StringComparer.Ordinal);
        var unnamed = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Source(), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
        {
            var code = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(code, @"const string \w*Event\w* = ""([a-z_]+(?:\.[a-z_]+)+)""")) events.Add(m.Groups[1].Value);
            if (Path.GetFileName(file) == "ConnectStore.cs")          // the exchange of connect names its event in a pair
                foreach (Match m in Regex.Matches(code, @"(?:ConnectRedeem\.\w+|result\.Known) => \(""(connect\.[a-z_]+)""")) events.Add(m.Groups[1].Value);
            // a call that writes: its own text up to the end of the statement, without the declarations of the writers
            foreach (Match m in Regex.Matches(code, @"(?<!Task )(?:\baudit\.Add(?!ToolCall)Async|\b(?:Try)?AuditAsync)\([^;]*;"))
            {
                var named = Regex.Matches(m.Value, @"""([a-z_]+(?:\.[a-z_]+)+|logout)""").Select(x => x.Groups[1].Value).ToList();
                events.UnionWith(named);
                if (named.Count == 0 && !Regex.IsMatch(m.Value, @"\bevt\b|Event\b|entry\.Item1|string userName")) unnamed.Add(Path.GetFileName(file) + ": " + m.Value);
            }
        }
        Assert.True(events.Count > 60, "the events of the code were not found");
        Assert.True(unnamed.Count == 0, "an event this test cannot read:\n" + string.Join("\n", unnamed));
        var texts = Texts.Load(typeof(Page).Assembly, typeof(Catalogue).Assembly);
        foreach (var (language, set) in texts)
        {
            var missing = events.Where(e => !set.Has("history." + e)).Order().ToList();
            Assert.True(missing.Count == 0, language + ": events without a text:\n" + string.Join("\n", missing));
            Assert.True(set.Has("history.other"));
        }
    }
}
