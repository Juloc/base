using Base.Ui;

namespace Base.Tests;

/// <summary>Suggestions under a list's search (decision 1181): the typed part is marked whatever its case, the words stay encoded, at most ten lines, no line that leads away unchecked.</summary>
public class SuggestTests
{
    [Fact]
    public void The_typed_part_is_marked_and_there_are_at_most_ten_lines()
    {
        var hits = Enumerable.Range(0, 14).Select(i => new SearchHit("Le<na " + i, "/mail/" + i)).Prepend(new SearchHit("bad", "javascript:alert(1)")).ToArray();
        var html = HtmlWriterTests.Render((ref Html h) => new SearchResults("LE<", [new SearchGroup("p", "t.a", hits)]) { Suggest = true }.Write(ref h), HtmlWriterTests.Texts([("t.a", "People")]));
        Assert.Contains("<mark>Le&lt;</mark>na 0", html);
        Assert.Equal(10, html.Split("<li>").Length - 1);
        Assert.DoesNotContain("javascript:", html);
    }
}
