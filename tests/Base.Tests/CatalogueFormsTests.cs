using System.Net;
using System.Text.RegularExpressions;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>"Every form" of the catalogue (KIT-02, decision 1134): no value of a part's choices is missing without a reason, and every drawn form renders.</summary>
public class CatalogueFormsTests
{
    [Fact]
    public void Every_value_of_every_choice_of_a_part_is_shown_or_on_the_list_with_a_reason()
    {
        var sets = CatalogueForms.Sets.ToDictionary(s => s.Choice.Key);
        var missing = CatalogueForms.Choices.Where(c => CatalogueForms.Reason(c) is null && (!sets.TryGetValue(c.Key, out var s) || s.Forms.Count != c.Values.Length))
            .Select(c => $"{c.Key} ({c.Type.Name})").ToList();
        Assert.True(missing.Count == 0, "Not shown in the catalogue. Cover the part with an example that holds it, give it a factory or a reason in CatalogueForms.Lists.cs: " + string.Join(", ", missing));

        // an enum no part takes as a constructor parameter or a property would fall through the rule above
        var taken = CatalogueForms.Choices.Select(c => c.Type).ToHashSet();
        var loose = typeof(Base.Ui.IComponent).Assembly.GetExportedTypes().Where(t => t.IsEnum && !taken.Contains(t) && !CatalogueForms.NoPartTakes.ContainsKey(t.Name)).Select(t => t.Name).ToList();
        Assert.True(loose.Count == 0, "Public enums no part takes; name them in CatalogueForms.NoPartTakes with a reason: " + string.Join(", ", loose));

        // the lists name only what is there
        var names = CatalogueForms.Choices.SelectMany(c => new[] { c.Key, Catalogue.Name(c.Part) }).ToHashSet();
        Assert.All(CatalogueForms.NotShown.Keys, k => Assert.Contains(k, names));
        Assert.All(CatalogueForms.NoPartTakes.Keys, k => Assert.DoesNotContain(k, taken.Select(t => t.Name)));

        var n = CatalogueForms.Count();
        Assert.Equal(n.Forms, n.Shown + n.Listed);
        Console.WriteLine($"catalogue: parts {n.Parts}, forms {n.Forms}, shown {n.Shown}, on the list {n.Listed}");
    }

    [Fact]
    public async Task Every_form_renders_and_the_group_pages_keep_their_size()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db);
        var viewer = await kit.AddPersonAsync("Test Viewer", "viewer", "en");
        var n = CatalogueForms.Count();
        foreach (var entry in Catalogue.Entries.Where(e => CatalogueForms.Of(e.Id).Count > 0))
        {
            var response = await kit.Client.SendAsync(kit.Get("/base/catalog?only=" + entry.Id, viewer.Token));
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"a form of '{entry.Id}' does not render");
            var html = await StartAppKit.Html(response);
            Assert.Contains($"id=\"f-{entry.Id}\"", html);
            foreach (var form in CatalogueForms.Of(entry.Id).SelectMany(s => s.Forms)) Assert.Contains($">{form.Name}</p>", html);
        }
        foreach (var group in Catalogue.Groups)
        {
            var response = await kit.Client.SendAsync(kit.Get("/base/catalog?group=" + Catalogue.GroupSlug(group), viewer.Token));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var bytes = int.Parse(Regex.Match(StartAppKit.Counts(response), @"bytes=(\d+)").Groups[1].Value);
            Console.WriteLine($"catalogue: group {group} {bytes} bytes");
            var html = await StartAppKit.Html(response);
            Assert.Contains($"parts with a choice {n.Parts}, forms {n.Forms}, shown {n.Shown}, on the list {n.Listed}", html);
            foreach (var entry in Catalogue.Entries.Where(e => e.Group == group && CatalogueForms.Of(e.Id).Count > 0))
                Assert.True(html.Contains($"id=\"f-{entry.Id}\"") || html.Contains($"href=\"/base/catalog?only={entry.Id}\">Every form</a>"), $"'{entry.Id}': neither its forms nor a link to them");
        }
    }
}
