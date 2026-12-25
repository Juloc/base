using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Base.Ui;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>A long choice has a search by itself (decision 1062): the border of 8, the opt-out, what stays as before, and the category picker without an address to ask.</summary>
public class LongChoiceTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Catalogue).Assembly);

    private static string Render(IComponent c)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real["en"], "test-token", null, null, null);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static Choice[] Choices(int n) => [.. Enumerable.Range(1, n).Select(i => new Choice("v" + i, "", "bookmark", Text: "Name " + i))];

    private static string Select(Choice[] choices, bool? search = null, bool dropdown = false) =>
        Render(new FormSelect("pick", "catalog.field.list", FormState.Empty, choices) { Search = search, Dropdown = dropdown });

    [Fact]
    public void Seven_choices_stay_the_browsers_own_list_and_eight_get_the_search()
    {
        var seven = Select(Choices(7));
        Assert.DoesNotContain("<b-dropdown", seven);
        Assert.DoesNotContain("data-icon", seven);
        var eight = Select(Choices(8));
        Assert.Contains("<b-dropdown", eight);
        Assert.Contains(" data-search ", eight);
        Assert.Equal(8, Regex.Matches(eight, "<option value=\"v\\d\" data-icon=\"bookmark\"").Count);
        Assert.Contains("<select class=\"select\" id=\"f-pick\" name=\"pick\">", eight);      // without script it is this select
    }

    [Fact]
    public void A_none_or_any_choice_is_not_counted() => Assert.DoesNotContain("<b-dropdown", Select([new Choice("", "", Text: "none"), .. Choices(7)]));

    [Fact]
    public void True_is_always_and_false_is_never()
    {
        Assert.Contains(" data-search ", Select(Choices(2), search: true));
        Assert.DoesNotContain("<b-dropdown", Select(Choices(40), search: false));
        var list = Select(Choices(40), search: false, dropdown: true);
        Assert.Contains("<b-dropdown", list);
        Assert.DoesNotContain(" data-search ", list);
        Assert.DoesNotContain("data-icon=", list);
    }

    [Fact]
    public void Below_eight_a_dropdown_is_written_as_before_icons_or_not()
    {
        var html = Select(Choices(7), dropdown: true);
        Assert.DoesNotContain("data-icon=", html);
        Assert.DoesNotContain(" data-search ", html);
    }

    private static PickerItem[] Items(int n) => [.. Enumerable.Range(1, n).Select(i => new PickerItem("i" + i, "Item " + i))];

    [Fact]
    public void A_picker_without_an_address_to_ask_narrows_its_own_items_from_eight_on()
    {
        Assert.DoesNotContain("cp-search", Render(new CategoryPicker("/pick", "c", Items(7))));
        var html = Render(new CategoryPicker("/pick", "c", Items(8)) { NewHref = "/new" });
        Assert.Contains("<div class=\"cp-search cp-local\"><div class=\"search\">", html);
        Assert.DoesNotContain("name=\"q\"", html);                                          // nothing is sent
        Assert.DoesNotContain("cp-find", html);
        Assert.Contains("class=\"cp-nothing\" hidden", html);
        Assert.Contains("cp-new", html);
        Assert.DoesNotContain("cp-search", Render(new CategoryPicker("/pick", "c", Items(40)) { Search = false }));
    }

    [Fact]
    public void A_picker_with_an_address_keeps_its_own_search_form_however_short()
    {
        var html = Render(new CategoryPicker("/pick", "c", Items(2)) { SearchAction = "/pick" });
        Assert.Contains("<form class=\"cp-search\" method=\"get\"", html);
        Assert.DoesNotContain("cp-local", html);
    }

    [Fact]
    public void The_list_and_the_picker_fold_marks_the_same_way()
    {
        var dom = Script("Script/dom.js");
        Assert.Contains(@"normalize('NFD').replace(/\p{M}/gu, '').toLowerCase()", dom);
        Assert.Contains("import { fold,", Script("Dropdown/Dropdown.js"));
        Assert.Contains("import { fold,", Script("CategoryPicker/CategoryPicker.js"));
        Assert.DoesNotContain("const fold =", Script("Dropdown/Dropdown.js"));
    }

    private static string Script(string file)
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "src", "Base.Ui"))) dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("src/Base.Ui");
        return File.ReadAllText(Path.Combine(dir, "src", "Base.Ui", "Components", file));
    }
}
