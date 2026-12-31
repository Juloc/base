using System.Text.Json;
using Base.Web.Catalogue;
using PartsMcp;

namespace Base.Tests;

/// <summary>The parts as data (<c>tools/PartsMcp</c>, UI layer plan step 6b): made from the catalogue and the types, never a file of the repository.</summary>
public class PartsJsonTests
{
    [Fact]
    public void Parts_json_names_the_variants_of_a_badge_and_covers_every_catalogue_id()
    {
        using var doc = JsonDocument.Parse(PartsBuild.Json(Repo.Root, Catalogue.Entries));
        var parts = doc.RootElement.GetProperty("parts").EnumerateArray().ToList();
        var badge = parts.Single(p => p.GetProperty("name").GetString() == "Badge");
        Assert.Equal("src/Base.Ui", badge.GetProperty("folder").GetString());
        var values = badge.GetProperty("variants").EnumerateArray().Single(v => v.GetProperty("enum").GetString() == "BadgeKind").GetProperty("values").EnumerateArray().Select(x => x.GetString()).ToList();
        Assert.Contains("Ok", values);
        Assert.Contains("Wait", values);
        Assert.Contains("Ok", badge.GetProperty("factories").EnumerateArray().Select(x => x.GetString()));
        var ids = parts.SelectMany(p => p.GetProperty("ids").EnumerateArray().Select(x => x.GetString()!)).ToHashSet();
        Assert.Equal(Catalogue.Entries.Select(e => e.Id).Distinct().Order(StringComparer.Ordinal), Catalogue.Entries.Select(e => e.Id).Where(ids.Contains).Distinct().Order(StringComparer.Ordinal));
    }
}
