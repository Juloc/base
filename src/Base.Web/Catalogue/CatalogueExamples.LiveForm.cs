using System.Globalization;
using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The example of the form that computes along (<c>LiveForm</c>). Same rules as <c>CatalogueExamples.cs</c>: the C# shown is the text between <c>// show</c> and <c>// end</c>.</summary>
internal static partial class CatalogueExamples
{
    /// <summary>What the example computes: one share of a total, or null when an entry is no number. The page's post checks with the same.</summary>
    internal static decimal? Share(string total, string parts, IDictionary<string, string>? wrong = null)
    {
        var okTotal = decimal.TryParse(total.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var t) && t <= 1_000_000_000m;
        var okParts = int.TryParse(parts, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and <= 1000;
        if (!okTotal) wrong?.Add("total", "invalid");
        if (!okParts) wrong?.Add("parts", "invalid");
        return okTotal && okParts ? t / n : null;
    }

    [Example("Forms", "Live calculator form", "A form whose result computes along (LiveForm): the server computes and writes the result; with script the form is posted after a short pause and only the result is swapped, so the focus and what is typed stay, and errors go to their fields. Without script the button does the same with a full page. A post with the token, nothing in the address, nothing stored. The result stays in sight while the fields scroll.", typeof(LiveForm), Wide = true)]
    private static IComponent LiveFormExample()
    {
        // show
        var form = Catalogue.State;                                   // the page's Form
        var total = Catalogue.Sent("total", "1200");                  // what was posted, else the start
        var parts = Catalogue.Sent("parts", "12");
        var each = Share(total, parts)?.ToString("0.00", CultureInfo.InvariantCulture) ?? "-";
        return new LiveForm(Catalogue.Here("calc=1"),
            [new NumberStrip("catalog.live.result", new NumberBox(Ic.Activity, each, "catalog.live.each"))],
            new FormControl("total", "catalog.live.total", form, start: total).Hints(inputmode: "decimal"),
            new FormControl("parts", "catalog.live.parts", form, start: parts).Hints(inputmode: "numeric"))
        { Name = "calc-result" };
        // end
    }
}
