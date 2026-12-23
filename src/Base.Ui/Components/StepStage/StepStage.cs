using System.Globalization;

namespace Base.Ui;

/// <summary>One step of a <see cref="StepStage"/>: its <paramref name="Title"/> ("Song") and its <paramref name="Content"/>.</summary>
public sealed record StageStep(string Title, IComponent Content);

/// <summary>
/// Steps one at a time on a page that fills the screen (decision 931): a close link, "1 of 3 · Song", the step's content, Back and Next, and a <see cref="KeepAwake"/>. Every step has its own address
/// (<c>address?step=2</c>), so without script Back and Next are plain links; with script the step changes in place, the arrow keys, space, Escape (the close link) and a swipe work.
/// A page adds it with <c>page.Door().Title(...).Add(new StepStage("/play/7", "/songs", c.Query(StepStage.Query), steps))</c>.
/// </summary>
public sealed class StepStage : IComponent
{
    /// <summary>The name of the query value that says which step shows.</summary>
    public const string Query = "step";

    private readonly string _address, _close;
    private readonly StageStep[] _steps;
    private readonly int _current;

    /// <param name="address">The page's own path (it may hold other query values, never <c>step</c>); a path of this server without a fragment.</param>
    /// <param name="closeHref">Where "close" and Escape lead: a path of this server.</param>
    /// <param name="step">The query value as it came (<c>c.Query(StepStage.Query)</c>): a number from 1; out of range goes to the nearest step, anything else to the first.</param>
    public StepStage(string address, string closeHref, string? step, params StageStep[] steps)
    {
        if (!Base.Service.RequestChecks.IsLocalPath(address) || address.Contains('#') || address.Contains("?step=", StringComparison.Ordinal) || address.Contains("&step=", StringComparison.Ordinal))
            throw new ArgumentException("The address of a stage is a path of this server without a fragment and without its own step value.", nameof(address));
        if (!Base.Service.RequestChecks.IsLocalPath(closeHref)) throw new ArgumentException("The way out of a stage is a path of this server.", nameof(closeHref));
        if (steps.Length == 0) throw new ArgumentException("A stage has at least one step.", nameof(steps));
        foreach (var s in steps) if (string.IsNullOrWhiteSpace(s.Title)) throw new ArgumentException("Every step has a title.", nameof(steps));
        _address = address;
        _close = closeHref;
        _steps = steps;
        _current = long.TryParse(step, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? (int)Math.Clamp(n, 1, steps.Length) : 1;
    }

    public void Write(ref Html h)
    {
        h.Use("c/StepStage.css");
        h.Use("c/StepStage.js");
        h.Open(Tag.BStage); h.Class("stage"u8);

        h.Open(Tag.Div); h.Class("stage-bar"u8);
        h.Open(Tag.A); ButtonLook.Classes(ref h, ButtonKind.Quiet, true, false); h.Class("stage-close"u8); h.Set(Attr.Href, _close);
        h.AttrT(Attr.AriaLabel, "stepstage.close"); h.AttrT(Attr.Title, "stepstage.close");
        Icon.Write(ref h, Ic.X);
        h.Close(Tag.A);
        h.Open(Tag.Span); h.Class("stage-count"u8); h.Set(Attr.Role, "status"); Count(ref h, _current); h.Close(Tag.Span);
        new KeepAwake().Write(ref h);
        h.Close(Tag.Div);

        h.Open(Tag.Div); h.Class("stage-body"u8);
        h.Open(Tag.Div); h.Class("stage-content"u8);
        for (var i = 1; i <= _steps.Length; i++)
        {
            h.Open(Tag.Section); h.Class("stage-step"u8); h.Set(Attr.AriaLabel, _steps[i - 1].Title);
            if (i != _current) h.Flag(Attr.Hidden);
            // the words of the bar for this step, for the script
            h.Open(Tag.Span); h.Class("stage-label"u8); h.Flag(Attr.Hidden); Count(ref h, i); h.Close(Tag.Span);
            _steps[i - 1].Content.Write(ref h);
            h.Close(Tag.Section);
        }
        h.Close(Tag.Div);
        h.Close(Tag.Div);

        h.Open(Tag.Nav); h.Class("stage-nav"u8); h.AttrT(Attr.AriaLabel, "stepstage.steps");
        Move(ref h, back: true);
        Move(ref h, back: false);
        h.Close(Tag.Nav);
        h.Close(Tag.BStage);
    }

    private void Count(ref Html h, int step)
    {
        h.T("stepstage.of", ("n", step), ("total", _steps.Length));
        h.Text(" · ");
        h.Text(_steps[step - 1].Title);
    }

    /// <summary>Back or Next: a link to the neighbour step, or, at an end, the same button without an address. The script needs the address of every step, so it is written as <c>data-address</c>.</summary>
    private void Move(ref Html h, bool back)
    {
        var target = back ? _current - 1 : _current + 1;
        h.Open(Tag.A); ButtonLook.Classes(ref h, back ? ButtonKind.Neutral : ButtonKind.Primary, false, false); ButtonLook.SizeClass(ref h, ButtonSize.Large); h.Class(back ? "stage-back"u8 : "stage-next"u8);
        if (target >= 1 && target <= _steps.Length) h.Set(Attr.Href, _address + (_address.Contains('?') ? "&" : "?") + Query + "=" + target.ToString(CultureInfo.InvariantCulture));
        else { h.Set(Attr.Role, "link"); h.Set(Attr.AriaDisabled, "true"); }
        h.Set(DataAddress, _address);
        if (back) Icon.Write(ref h, Ic.Left);
        h.T(back ? "stepstage.back" : "stepstage.next");
        if (!back) Icon.Write(ref h, Ic.Right);
        h.Close(Tag.A);
    }

    private static readonly Attr DataAddress = Attr.UrlOf("data-address");
}
