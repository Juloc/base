using Base.Core;
using Base.Ui;

namespace Base.PartsFixtureA;

/// <summary>A page with a live form (decision 937) behind a permission a viewer lacks, for the tests of the post: it computes a sum, stores nothing.</summary>
[Page("/part-live", "items.write")]
public sealed class PartLivePage : Page
{
    private string _a = "0", _b = "0";
    private int? _sum;

    public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;

    public override ValueTask<PageResult> Post(PageContext c, FormData form)
    {
        (_a, _b) = (form.Get("a"), form.Get("b"));
        var wrong = new Dictionary<string, string>();
        if (!int.TryParse(_a, out var a)) wrong["a"] = "invalid";
        if (!int.TryParse(_b, out var b)) wrong["b"] = "invalid";
        if (wrong.Count > 0) return ValueTask.FromResult(PageResult.From(new Error(ErrorKind.Invalid, "invalid", "Not a number.", wrong)));
        _sum = a + b;
        return ValueTask.FromResult(PageResult.Render());
    }

    public override void Define(PageBody page) => page.Title("parta.title").Add(new LiveForm("/part-live",
        [new El(Tag.P, new Text(_sum is { } s ? "sum " + s : "no sum"))],
        new FormControl("a", "parta.title", Form, start: _a), new FormControl("b", "parta.title", Form, start: _b)));
}
