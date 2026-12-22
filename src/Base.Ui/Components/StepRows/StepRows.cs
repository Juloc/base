namespace Base.Ui;

/// <summary>Where a step of <see cref="StepRows"/> stands.</summary>
public enum StepState { Done, Now, Open }

/// <summary>
/// One row of <see cref="StepRows"/>. <see cref="Title"/> and <see cref="Sub"/> are texts of the data (encoded when written). At the end of the row stands <see cref="EndText"/> or <see cref="End"/> (a <see cref="StateTag"/> or a <see cref="Badge"/>);
/// <see cref="Href"/> makes the whole row a link, <see cref="Action"/> puts a control at the end instead (a link cannot hold one, so a row has at most one of the two).
/// </summary>
public sealed record StepRow(StepState State, string Title)
{
    public string? Sub { get; init; }
    public string? EndText { get; init; }
    public IComponent? End { get; init; }
    public string? Href { get; init; }
    public IComponent? Action { get; init; }
}

/// <summary>
/// An ordered list of numbered steps with a state each (decision 913): the number in a round mark (a check when the step is done), the title, a second line and an optional end. With <see cref="FoldDone"/> three or more done steps at the start fold into
/// one line "6 done" (the browser's own details element, no script); when every step is done the list stays open. <see cref="StartAt"/> is the number of the first row. Not <see cref="TextSteps"/> (sentences of an instruction) or <see cref="FlowSteps"/> (where a flow stands).
/// </summary>
public sealed class StepRows(params StepRow[] rows) : IComponent
{
    public bool FoldDone { get; init; }

    public int StartAt { get; init; } = 1;

    /// <summary>The text of the folded line, with <c>{n}</c> for the count.</summary>
    public string FoldKey { get; init; } = "steprows.done";

    /// <summary>How many leading rows fold away: the run of done rows at the start when it is three or more and something is left after it, else none.</summary>
    internal static int FoldCount(IReadOnlyList<StepState> states)
    {
        var n = 0;
        while (n < states.Count && states[n] == StepState.Done) n++;
        return n >= 3 && n < states.Count ? n : 0;
    }

    public void Write(ref Html h)
    {
        var states = new StepState[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            if (rows[i].Href is not null && rows[i].Action is not null) throw new InvalidOperationException("A step row is a link or has an action, not both.");
            states[i] = rows[i].State;
        }
        var fold = FoldDone ? FoldCount(states) : 0;
        h.Open(Tag.Div); h.Class("step-rows"u8);
        if (fold > 0)
        {
            h.Open(Tag.Details); h.Class("step-fold"u8);
            h.Open(Tag.Summary);
            Icon.Write(ref h, Ic.Check);
            h.Open(Tag.Span); h.Class("g"u8); h.T(FoldKey, ("n", fold)); h.Close(Tag.Span);
            Icon.Write(ref h, Ic.Down);
            h.Close(Tag.Summary);
            List(ref h, 0, fold);
            h.Close(Tag.Details);
        }
        List(ref h, fold, rows.Length);
        h.Close(Tag.Div);
    }

    private void List(ref Html h, int from, int to)
    {
        h.Open(Tag.Ol); h.Class("list"u8);
        for (var i = from; i < to; i++)
        {
            var r = rows[i];
            h.Open(Tag.Li);
            var tag = r.Href is null ? Tag.Div : Tag.A;
            h.Open(tag); h.Class("row"u8); h.Class("step-row"u8); h.Class(r.State switch { StepState.Done => "is-done"u8, StepState.Now => "is-now"u8, _ => "is-open"u8 });
            if (r.Href is not null) h.Set(Attr.Href, r.Href);
            if (r.State == StepState.Now) h.Set(Attr.AriaCurrent, "step");
            h.Open(Tag.Span); h.Class("step-no"u8); h.Set(Attr.AriaHidden, "true");
            if (r.State == StepState.Done) Icon.Write(ref h, Ic.Check); else h.Number(StartAt + i);
            h.Close(Tag.Span);
            h.Open(Tag.Span); h.Class("g"u8);
            h.Open(Tag.Span); h.Class("rn"u8); h.Text(r.Title); h.Close(Tag.Span);
            if (r.Sub is not null) { h.Open(Tag.Span); h.Class("rm"u8); h.Text(r.Sub); h.Close(Tag.Span); }
            h.Close(Tag.Span);
            if (r.State == StepState.Done) { h.Open(Tag.Span); h.Class("sr-only"u8); h.T("steps.done"); h.Close(Tag.Span); }
            if (r.EndText is not null) { h.Open(Tag.Span); h.Class("rm"u8); h.Class("step-tail"u8); h.Text(r.EndText); h.Close(Tag.Span); }
            r.End?.Write(ref h);
            r.Action?.Write(ref h);
            h.Close(tag);
            h.Close(Tag.Li);
        }
        h.Close(Tag.Ol);
    }
}
