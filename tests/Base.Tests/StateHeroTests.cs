using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>The state hero (decision 965): tile, sentence, line of why, body; the app's words encoded, no inline style.</summary>
public class StateHeroTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly);

    private static string Render(IComponent c, PageUses? uses = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "tok", null, uses);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void The_hero_writes_tile_status_and_why_and_no_body()
    {
        var uses = new PageUses();
        var html = Render(new StateHero("Asleep since 10:44", "Wakes at 18:00"), uses);
        Assert.Contains("class=\"card shero\"", html);
        Assert.Contains("class=\"shero-mark shero-accent\" aria-hidden=\"true\"", html);
        Assert.Contains("class=\"shero-state\" role=\"status\">Asleep since 10:44</div>", html);
        Assert.Contains("class=\"shero-why\">Wakes at 18:00</div></div></div></section>", html);
        Assert.DoesNotContain("style", html);
        Assert.Contains("c/StateHero.css", uses.Files);
    }

    [Fact]
    public void The_body_stands_under_the_head_and_the_tone_colours_only_the_tile()
    {
        var html = Render(new StateHero("Awake", "", new DayBar("daybar.today", [new DayBarRow([])])) { Tone = StateTone.Ok, Symbol = "nothing-like-this" });
        Assert.Contains("shero-mark shero-ok", html);
        Assert.Contains("<svg class=\"icon\"", html);
        Assert.Contains("</div></div></div><div class=\"dbar bare\"", html);
        Assert.Equal(2, html.Split("shero-ok").Length);
    }

    [Fact]
    public void Words_of_the_app_are_encoded()
    {
        var html = Render(new StateHero("<b>\"A\" & B</b>", "<script>x</script>"));
        Assert.DoesNotContain("<b>", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;b&gt;&quot;A&quot; &amp; B&lt;/b&gt;", html);
    }
}
