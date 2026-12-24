using System.Buffers;
using System.Text;
using Base.Ui;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>A link button that is off keeps its place as a disabled button that says why, and has no address.</summary>
public class LinkButtonOffTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Catalogue).Assembly);

    private static string Render(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "tok", null, null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void Off_it_is_a_disabled_button_with_the_reason_as_its_tooltip_and_no_address()
    {
        var off = Render(new LinkButton("/somewhere", "common.back", ButtonKind.Outline) { OffKey = "catalog.btn.off_why", Mini = true, PhoneRound = true });
        Assert.StartsWith("<button", off);
        Assert.Contains("disabled", off);
        Assert.Contains("title=\"Not possible right now.\"", off);
        Assert.Contains("phone-round", off);
        Assert.DoesNotContain("/somewhere", off);
        Assert.StartsWith("<a", Render(new LinkButton("/somewhere", "common.back", ButtonKind.Outline)));
    }
}
