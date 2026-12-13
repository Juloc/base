using Base.Ui;

namespace Base.Tests;

/// <summary>A third interface language (decision 561): de and en stay complete, a further language falls back to English per key, and a listed language without a file stops the start.</summary>
public class ThirdLanguageTests
{
    private static readonly string[] Three = ["de", "en", "id"];

    private static (string, Func<string, TextReader?>) Module(string name, string de, string en, string? id) =>
        (name, l => l switch { "de" => new StringReader(de), "en" => new StringReader(en), "id" => id is null ? null : new StringReader(id), _ => null });

    private static string Text(TextSet set, string key) => System.Text.Encoding.UTF8.GetString(set.Get(key));

    [Fact]
    public void A_key_the_third_language_lacks_reads_as_english()
    {
        var all = Texts.LoadModules(Three, [Module("Base.Ui", "save = Speichern\nopen = Offnen", "save = Save\nopen = Open", null), Module("App", "settings = Einstellungen\nsave2 = Sichern", "settings = Settings\nsave2 = Keep", "settings = Pengaturan")]);
        Assert.Equal("Pengaturan", Text(all["id"], "settings"));
        Assert.Equal("Keep", Text(all["id"], "save2"));
        Assert.Equal("Save", Text(all["id"], "save"));
        Assert.Equal("id", all["id"].Language);
        Assert.Equal(Three, all["de"].Offered);
    }

    [Fact]
    public void German_and_english_must_still_match()
    {
        var e = Assert.Throws<InvalidOperationException>(() => Texts.LoadModules(Three, [Module("App", "a = 1\nb = 2", "a = 1", "a = x")]));
        Assert.Contains("'b' only in de", e.Message);
    }

    [Fact]
    public void A_listed_language_without_a_file_in_the_app_stops_the_start_but_not_in_the_base()
    {
        Texts.LoadModules(Three, [Module("Base.Ui", "a = 1", "a = 1", null), Module("App", "b = 1", "b = 1", "b = x")]);
        var e = Assert.Throws<InvalidOperationException>(() => Texts.LoadModules(Three, [Module("Base.Ui", "a = 1", "a = 1", null), Module("App", "b = 1", "b = 1", null)]));
        Assert.Contains("App has no texts/id.txt", e.Message);
        Assert.Contains("BaseAppOptions.Languages", e.Message);
    }

    [Fact]
    public void A_line_the_third_language_has_without_an_english_line_is_refused()
    {
        var e = Assert.Throws<InvalidOperationException>(() => Texts.LoadModules(Three, [Module("App", "a = 1", "a = 1", "a = x\nzzz = y")]));
        Assert.Contains("'zzz'", e.Message);
    }

    [Fact]
    public void The_override_mark_is_checked_between_every_pair_that_has_the_key()
    {
        var baseModule = Module("Base.Ui", "save = a", "save = a", "save = a");
        // marked in de and en but not in id: refused
        Assert.Throws<InvalidOperationException>(() => Texts.LoadModules(Three, [baseModule, Module("App", "#! override\nsave = b", "#! override\nsave = b", "save = b")]));
        // marked in id only: refused
        Assert.Throws<InvalidOperationException>(() => Texts.LoadModules(Three, [baseModule, Module("App", "save = b", "save = b", "#! override\nsave = b")]));
        // id has no line for the key: fine
        var all = Texts.LoadModules(Three, [baseModule, Module("App", "#! override\nsave = b\nx = 1", "#! override\nsave = c\nx = 1", "x = 2")]);
        Assert.Equal("c", Text(all["id"], "save"));
    }

    [Fact]
    public void The_languages_of_an_app_start_with_de_and_en_and_are_codes()
    {
        Assert.Throws<InvalidOperationException>(() => Texts.LoadModules(["en", "de"], [Module("App", "a = 1", "a = 1", null)]));
        Assert.Throws<InvalidOperationException>(() => Texts.LoadModules(["de", "en", "ID"], [Module("App", "a = 1", "a = 1", "a = 1")]));
        Assert.Throws<InvalidOperationException>(() => Texts.LoadModules(["de", "en", "id", "id"], [Module("App", "a = 1", "a = 1", "a = 1")]));
    }
}
