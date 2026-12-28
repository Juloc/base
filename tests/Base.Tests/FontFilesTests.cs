using System.Text.RegularExpressions;

namespace Base.Tests;

/// <summary>The font of the look is two files (decision 1084): the small one every page loads, and the rest for letters our pages are not written in.</summary>
public partial class FontFilesTests
{
    [GeneratedRegex(@"InterTight(?<file>Variable|More)\.woff2""\) format\(""woff2""\);\s*unicode-range: (?<range>[^;]+);")]
    private static partial Regex Face();

    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [Fact]
    public void The_ranges_of_the_stylesheet_are_the_ones_the_files_were_made_with_and_the_first_file_stays_small()
    {
        var root = Root();
        var script = File.ReadAllText(Path.Combine(root, "scripts", "font-split.sh"));
        var faces = Face().Matches(File.ReadAllText(Path.Combine(root, "src", "Base.Ui", "Kit", "tokens.css"))).ToDictionary(m => m.Groups["file"].Value, m => m.Groups["range"].Value.Replace(" ", "", StringComparison.Ordinal));
        Assert.Contains($"\nSMALL={faces["Variable"]}\n", script);
        Assert.Contains($"\nMORE={faces["More"]}\n", script);
        Assert.InRange(new FileInfo(Path.Combine(root, "src", "Base.Ui", "Kit", "fonts", "InterTightVariable.woff2")).Length, 1, 70_000);
    }
}
