namespace Base.Ui;

/// <summary>
/// A form whose result computes along while the person types (decision 937): a calculator. The server computes and writes the result; with script (<c>Swap.js</c>, the post-and-swap of <see cref="Swap"/>) the form is posted
/// after a short pause and ONLY the result is put in place, so the focus, the caret and what is typed stay; the errors of a wrong entry go to their fields; an older answer never overwrites a newer one. Without script the button
/// sends the form and the page comes back as a whole (PAGE-01). It is a post with the session's token (SEC-04), so no value is ever in an address, and the answer is <c>no-store</c> as every page's; the page stores nothing.
/// The result stays in sight while the fields scroll: on top under the app bar in a narrow place, beside the fields in a wide one.
/// <para>
/// The page: <c>Post</c> reads the fields, computes, and answers <see cref="PageResult.Render"/> (give the fields what was read as their <c>start</c>, so the page without script shows it again); a wrong entry is
/// <see cref="PageResult.From"/>. Give the result the same shape in every state (empty, wrong entry, computed), so nothing jumps, and the same parts from the first load (a script of a part that only appears later is not loaded).
/// The result may hold forms of its own; the fields are this form's children.
/// </para>
/// </summary>
public sealed class LiveForm(string action, IComponent[] result, params IComponent[] fields) : IComponent
{
    /// <summary>The name of the result as a part of the page (<see cref="SwapPart"/>); two live forms on one page need two names.</summary>
    public string Name { get; init; } = "result";

    /// <summary>The words of the button that sends the form without script (and after a failed send).</summary>
    public string ButtonKey { get; init; } = "form.calculate";

    public void Write(ref Html h)
    {
        Swap.Open(ref h, [Name], live: true);
        h.Open(Tag.Div); h.Class("live-form"u8);
        h.Open(Tag.Div); h.Class("live-grid"u8);
        h.Open(Tag.Div); h.Class("live-result"u8); h.Set(AriaLive, "polite");
        new SwapPart(Name, result).Write(ref h);
        h.Close(Tag.Div);
        new Form(action, [.. fields, new El(Tag.Div, new Button(ButtonKey, ButtonKind.Primary)).Class("live-go")]) { Layout = "live-fields" }.Write(ref h);
        h.Close(Tag.Div);
        h.Close(Tag.Div);
        h.Close(Tag.BSwap);
    }

    private static readonly Attr AriaLive = Attr.Of("aria-live");
}
