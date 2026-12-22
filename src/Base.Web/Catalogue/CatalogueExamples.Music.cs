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

    [Example("Music", "Score", "A score the server writes as svg from a small model (ScoreSheet): one staff for one hand or a grand staff for both, key and time signature, ledger lines, accidentals, stems, flags, dots, rests, finger numbers and note names (German says H). Lines holds two measures in each svg; with both hands in a wide box, or in a low window, two systems stand side by side. Band is one long line a script moves. A script sets ok, late, miss and now on a note and on on a beat's cursor.", typeof(ScoreView), typeof(ScoreSheet), typeof(ScoreMeasure), typeof(ScoreNote), typeof(ScoreHands), typeof(ScoreLayout), Wide = true)]
    private static IComponent ScoreExample()
    {
        // show
        var sheet = new ScoreSheet(4, 4, 1, [
            new([new("r1", "E4", 1, 3), new("r2", "E4", 1, 3), new("r3", "F#4", 1, 4), new("r4", "G4", 1, 5)], [new("l1", "C3", 4, 5)]),
            new([new("r5", "G4", 1, 5), new("r6", "F4", 1, 4), new("r7", "E4", 1, 3), new("r8", "D4", 1, 2)], [new("l2", "G3", 4, 1)]),
            new([new("r9", "C4", 1.5, 1), new("r10", "D4", 0.5, 2), new("r11", "Bb4", 0.5, 4), new("r12", "B4", 0.5, 5), ScoreNote.Rest("r13", 1)], [new("l3", "C3", 2, 5), new("l4", "E3", 2, 3)]),
            new([new("r14", "D4", 2, 2) { Tie = true }, new("r15", "D4", 2, 2)], [ScoreNote.Rest("l5", 4)]),
        ]);
        return new El(Tag.Div,
            new ScoreView(sheet),
            new ScoreView(sheet) { Hands = ScoreHands.Both, Names = true, LastMeasure = 2 },
            new ScoreView(sheet) { Hands = ScoreHands.Left, Fingers = false },
            new ScoreView(sheet) { Hands = ScoreHands.Both, Layout = ScoreLayout.Band }).Class("stack");
        // end
    }

    [Example("Music", "Piano keys", "A keyboard of real buttons, each with data-k (its midi number) and its name for a screen reader. The states are classes: down (pressed), next (to be played, left for the left hand), bad (wrong), and the finger number on a key. A script of the app sets the same classes while the person plays.", typeof(PianoKeys), Wide = true)]
    private static IComponent PianoKeysExample()
    {
        // show
        return new El(Tag.Div,
            new PianoKeys("C3", 15) { NextRight = [64], NextLeft = [48], Fingers = new Dictionary<int, int> { [64] = 3, [48] = 5 } },
            new PianoKeys("C4", 8) { Pressed = [60], Wrong = [62], NextRight = [66], Names = false }).Class("stack");
        // end
    }

    [Example("Music", "Measure keys", "The measures of a piece as keys, each a link (practise this measure): coloured when it went well or stuck, ringed when it is being played, faded outside the range in practice.", typeof(MeasureKeys), typeof(MeasureKey), typeof(MeasureState), Wide = true)]
    private static IComponent MeasureKeysExample()
    {
        // show
        return new MeasureKeys([
            new(1, "/base/catalog", MeasureState.Ok, InRange: false), new(2, "/base/catalog", MeasureState.Ok), new(3, "/base/catalog", MeasureState.Late),
            new(4, "/base/catalog", Current: true), new(5, "/base/catalog"), new(6, "/base/catalog"), new(7, "/base/catalog", InRange: false), new(8, "/base/catalog", InRange: false)]);
        // end
    }

    [Example("Music", "Practice stage", "The page without a menu for practising: PageBody.WholeWindow() takes the shell away, and the page adds this one part: the head (back, title, measure keys, icon actions), the sheet, a column for the settings that closes (on a narrow or low window it is a sheet from below; no script) and the keys. Here it is held in a box.", typeof(PracticeStage), Wide = true)]
    private static IComponent PracticeStageExample()
    {
        // show
        var sheet = new ScoreSheet(4, 4, 0, [
            new([new("a1", "E4", 1, 3), new("a2", "E4", 1, 3), new("a3", "F4", 1, 4), new("a4", "G4", 1, 5)], [new("b1", "C3", 4, 5)]),
            new([new("a5", "G4", 1, 5), new("a6", "F4", 1, 4), new("a7", "E4", 1, 3), new("a8", "D4", 1, 2)], [new("b2", "G3", 4, 1)]),
            new([new("a9", "C4", 1, 1), new("a10", "C4", 1, 1), new("a11", "D4", 1, 2), new("a12", "E4", 1, 3)], [new("b3", "C3", 4, 5)]),
            new([new("a13", "E4", 1.5, 3), new("a14", "D4", 0.5, 2), new("a15", "D4", 2, 2)], [new("b4", "G3", 4, 1)]),
        ]);
        return new PracticeStage
        {
            Held = true,
            BackHref = "/base/catalog",
            Title = "Ode to Joy",
            Sub = "L. v. Beethoven",
            Measures = new MeasureKeys([new(1, "/base/catalog", Current: true), new(2, "/base/catalog"), new(3, "/base/catalog"), new(4, "/base/catalog")]),
            Actions = [new LinkButton("/base/catalog", "catalog.practice.again", ButtonKind.Quiet) { IconName = Ic.Refresh, IconOnly = true }],
            Status = new El(Tag.Span, Badge.Wait("catalog.practice.play"), new El(Tag.Span, new T("catalog.practice.hint")).Class("rm")).Class("cluster"),
            Sheet = new ScoreView(sheet),
            Side = new El(Tag.P, new T("catalog.practice.side")).Class("muted"),
            Keys = new PianoKeys("C3", 15) { Phone = ("C4", 8), Wide = ("C3", 22), NextRight = [64], Fingers = new Dictionary<int, int> { [64] = 3 } },
        };
        // end
    }
}
