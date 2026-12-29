using System.Diagnostics;
using Base.Ui;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>The catalogue's group "This app" (decision 1137): the parts of the app's own assembly, its drawn examples and the count of its own CSS.</summary>
public class CatalogueAppTests
{
    private const string Sheet = "/* a:b */ .a:hover { color: red; margin: 0 }\n.b { & :focus { width: calc(1px; 2px) } content: \"x: y; }\" }\n@keyframes k { from { opacity: 0 } to { opacity: 1 } }\n@font-face { font-family: f; src: url(a) }";

    public sealed class OwnPart(string word) : IComponent
    {
        public void Write(ref Html h) => h.Text(word);
    }

    [Example("This app", "Own part", "A part of the app.", typeof(OwnPart))]
    public static IComponent OwnPartExample() => new OwnPart("drawn by the app");

    [Fact]
    public void The_apps_own_parts_and_examples_are_read_and_base_is_not_asked()
    {
        var read = CatalogueApp.Load([typeof(CatalogueAppTests).Assembly], null);
        Assert.Contains(read.Parts, p => p.Name == "OwnPart" && p.Namespace == "Base.Tests");
        Assert.DoesNotContain(read.Parts, p => p.Namespace.StartsWith("Base.Ui", StringComparison.Ordinal));
        var demo = Assert.Single(read.Demos, d => d.Title == "Own part");
        Assert.Equal(["OwnPart"], demo.Covers);
        Assert.IsType<OwnPart>(demo.Make());
    }

    [Fact]
    public async Task The_css_is_counted_as_the_script_counts_it()
    {
        Assert.Equal(8, CatalogueApp.Declarations(Sheet));
        var python = new[] { "/usr/bin/python3", "/usr/local/bin/python3" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(python is null, "python3 is not installed here");
        var start = new ProcessStartInfo(python!) { RedirectStandardInput = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "-I", "-c", "import runpy,sys,tempfile,pathlib\nm=runpy.run_path(sys.argv[1])\nd=pathlib.Path(tempfile.mkdtemp()); (d/'src').mkdir(); (d/'src'/'a.css').write_text(sys.stdin.read()); print(m['own_css'](d))", Repo.Path_("tools", "kit-override.py") })
            start.ArgumentList.Add(a);
        using var process = Process.Start(start)!;
        await process.StandardInput.WriteAsync(Sheet);
        process.StandardInput.Close();
        var said = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.Equal("8", said.Trim());
    }
}
