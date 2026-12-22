using Base.Core;
using Base.Service;
using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>What the catalogue's sentence field asks: the plate for the text typed, and the dialog "Change" opens. It saves nothing; the day is fixed.</summary>
[Page("/base/catalog/sentence", Permissions.Session, PostOnly = true)]
internal sealed class CatalogueSentencePage : Page
{
    private Sentence? _read;
    private bool _change;

    internal static readonly SentenceRules Rules = new()
    {
        DayLeads = ["am", "bis", "zum", "until"],
        Lists =
        [
            new("subject", [new(Guid.Parse("00000000-0000-0000-0000-000000000001"), "BHF"), new(Guid.Parse("00000000-0000-0000-0000-000000000002"), "BEF II") { Also = ["Musik"] },
                new(Guid.Parse("00000000-0000-0000-0000-000000000003"), "Deutsch")]) { Mark = '#', Bare = true },
        ],
    };

    /// <summary>The app's part of the plate: the subject before the day, and a badge.</summary>
    internal static SentencePlate Plate(Sentence? read) => new(read)
    {
        IconName = Ic.Bookmark, Lead = read?.Pick("subject")?.Name, Badges = read?.Priority is { } p ? [new PlateBadge("!" + p, Ic.Alert)] : [],
    };

    public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

    public override ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        _read = SentenceReader.Read(form.Get("sentence"), new DateOnly(2027, 1, 15), Rules);
        _change = c.Query("change") == "1";
        return ValueTask.FromResult(PageResult.Render());
    }

    public override void Define(PageBody page)
    {
        if (!_change) { page.Title("catalog.title").Alone(null).Add(Plate(_read)); return; }
        const string id = "sf-change-form";
        page.Title("catalog.sf.dialog").Add(new DialogCard("catalog.sf.dialog", "/base/catalog",
            [new Form("/base/catalog", new FormControl("title", "catalog.field.title", FormState.Empty, start: _read?.Title ?? "")) { Id = id }],
            [],
            [new LinkButton("/base/catalog", "common.cancel", ButtonKind.Quiet) { IconName = Ic.X }, new Button("common.save", ButtonKind.Primary) { FormId = id, IconName = Ic.Check }]));
    }
}
