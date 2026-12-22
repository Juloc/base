using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The examples of the parts for a learning app for an instrument: numbered steps, a score, a keyboard and the practice page. The same rules as in <c>CatalogueExamples.cs</c>.</summary>
internal static partial class CatalogueExamples
{
    [Example("Lists", "Step rows", "Numbered steps with a state each: done carries a check, the current one is filled with the accent, the rest wait. A step is a link (the whole row), or has an action of its own at the end. FoldDone folds three or more done steps at the start into one line that opens without script; StartAt sets the first number.", typeof(StepRows), typeof(StepRow), typeof(StepState))]
    private static IComponent StepRowsExample()
    {
        // show
        return new El(Tag.Div,
            new Card("catalog.steprows.plan", new StepRows(
                new StepRow(StepState.Done, "Check your posture") { Sub = "Loose wrist, round fingers", Href = "/base/catalog", End = Badge.Ok("catalog.steprows.done") },
                new StepRow(StepState.Done, "Listen") { Sub = "Twice, once counting along", Href = "/base/catalog" },
                new StepRow(StepState.Now, "Count aloud and tap") { Sub = "On one key, speed 60", Href = "/base/catalog", End = new Badge("catalog.steprows.now", "accent") { IconName = "play" } },
                new StepRow(StepState.Open, "Play") { Sub = "The piano listens and waits", Href = "/base/catalog", EndText = "6 min" },
                new StepRow(StepState.Open, "Once in time") { Sub = "Then the lesson is done", Action = new LinkButton("/base/catalog", "catalog.steprows.skip", ButtonKind.Quiet) })),
            new Card("catalog.steprows.long", new StepRows(
                new StepRow(StepState.Done, "The keyboard") { Href = "/base/catalog" },
                new StepRow(StepState.Done, "Posture and distance") { Href = "/base/catalog" },
                new StepRow(StepState.Done, "Finger numbers") { Href = "/base/catalog" },
                new StepRow(StepState.Done, "The hand's natural shape") { Href = "/base/catalog" },
                new StepRow(StepState.Now, "A steady pulse") { Sub = "Rhythm · 5 min", Href = "/base/catalog" },
                new StepRow(StepState.Open, "Two fingers in turn") { Sub = "Technique · 5 min", Href = "/base/catalog" })
            { FoldDone = true, StartAt = 8 })).Class("stack");
        // end
    }
}
