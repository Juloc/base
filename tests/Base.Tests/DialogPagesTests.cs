using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;
using Base.Web;

namespace Base.Tests;

/// <summary>Which pages an ordinary link opens as a window (DIALOG-01, decision 1090): found in the compiled code, given to the browser as route patterns.</summary>
public class DialogPagesTests
{
    [Theory]
    [InlineData("/people/new", "/people/new", true)]
    [InlineData("/people/new", "/people/newer", false)]
    [InlineData("/people/{id:guid}/role", "/people/00000000-0000-7000-8000-000000000001/role", true)]
    [InlineData("/people/{id:guid}/role", "/people/new/role", false)]
    [InlineData("/n/{number:int}", "/n/42", true)]
    [InlineData("/n/{number:int}", "/n/x", false)]
    [InlineData("/a/{name}.txt", "/a/x.txt", true)]
    [InlineData("/a/{id?}", "/a", true)]
    [InlineData("/a/{id?}", "/a/1", true)]
    [InlineData("/a/{id?}", "/a/1/2", false)]
    [InlineData("/f/{**path}", "/f/one/two", true)]
    public void A_route_is_a_pattern_of_its_paths(string route, string path, bool matches) =>
        Assert.Equal(matches, Regex.IsMatch(path, DialogPages.Pattern(route), RegexOptions.IgnoreCase));

    [Page("/x/direct", "p")]
    private class Direct : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.AddDialog(new ConfirmDialog("a", [], "b", "/c", "/d"));
    }

    private sealed class Inherited : Direct;

    private static class Helper { public static void Card(PageBody page) => page.AddDialog(new ConfirmDialog("a", [], "b", "/c", "/d")); }

    private sealed class ThroughHelper : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => Helper.Card(page);
    }

    private sealed class ListPage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override void Define(PageBody page) => page.Title("a");
    }

    [Theory]
    [InlineData(typeof(Direct), true)]
    [InlineData(typeof(Inherited), true)]
    [InlineData(typeof(ThroughHelper), true)]
    [InlineData(typeof(ListPage), false)]
    public void A_page_that_puts_a_dialog_on_itself_is_found(Type page, bool dialog) => Assert.Equal(dialog, DialogPages.IsDialog(page));

    /// <summary>The search against the sources: every page of the base whose class says <c>AddDialog</c> is in the module, and no list page is.</summary>
    [Fact]
    public void Every_dialog_page_of_the_base_is_found()
    {
        var pages = typeof(BaseApp).Assembly.GetTypes().Where(t => !t.IsAbstract && t.IsAssignableTo(typeof(Page)) && t.GetCustomAttribute<PageAttribute>() is { PostOnly: false }).ToList();
        var sources = string.Join('\n', Directory.EnumerateFiles(Repo.Path_("src", "Base.Web"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("obj", StringComparison.Ordinal)).Select(File.ReadAllText));
        var classes = Regex.Split(sources, @"(?m)^(?=(?:\[|(?:public |internal )?(?:sealed |abstract |static |partial )*class ))");
        var written = pages.Where(t => classes.Any(c => Regex.IsMatch(c, $@"\bclass {t.Name}\b") && c.Contains("AddDialog(", StringComparison.Ordinal))).ToList();
        Assert.NotEmpty(written);
        Assert.Empty(written.Where(t => !DialogPages.IsDialog(t)).Select(t => t.Name));
        var module = Encoding.UTF8.GetString(DialogPages.Module([typeof(BaseApp).Assembly]));
        Assert.Contains("'^/people/new/?$'", module);
        Assert.DoesNotContain("'^/people/?$'", module);
        TestContext.Current.TestOutputHelper!.WriteLine($"{pages.Count(DialogPages.IsDialog)} dialog pages of {pages.Count}, {written.Count} of them say AddDialog in their class: {string.Join(' ', pages.Where(DialogPages.IsDialog).Select(t => t.GetCustomAttribute<PageAttribute>()!.Route))}");
    }
}
