using Base.Ui;

namespace Base.Tests;

/// <summary>The browser gets the files without their comments (decision 1082), and nothing in them changes its meaning.</summary>
public class LeanFilesTests
{
    [Theory]
    [InlineData("a { b: c; } /* why */\n/* two\nlines */\nd { e: f; }", "a { b: c; }\nd { e: f; }\n")]
    [InlineData("a::after { content: \"/* no */\"; }", "a::after { content: \"/* no */\"; }\n")]
    [InlineData("a { b: url(data:x/*y*/z); }", "a { b: url(data:x/*y*/z); }\n")]
    [InlineData("a/**/b { c: d; }", "a b { c: d; }\n")]
    [InlineData("/*! licence */\na { b: c; }", "/*! licence */\na { b: c; }\n")]
    public void A_stylesheet_loses_its_comments_only(string css, string expected) => Assert.Equal(expected, LeanFiles.Style(css));

    [Theory]
    [InlineData("// why\nconst a = 1; // stays\n  /* two\n  lines */\nb('//c');", "const a = 1; // stays\nb('//c');\n")]
    [InlineData("const t = `one\n// content\n`;", "const t = `one\n// content\n`;")]
    [InlineData("/* a */ go();", "/* a */ go();\n")]
    public void A_script_loses_the_comments_on_lines_of_their_own_only(string js, string expected) => Assert.Equal(expected, LeanFiles.Script(js));
}
