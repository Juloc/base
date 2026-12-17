using Base.Core;

namespace Base.Ui;

/// <summary>
/// SPIKE of the pattern "setup step" (decisions 802 and 803): the app gives the step number, its name and title, the fields and where Back and Next lead; base fixes <see cref="StepCard"/> with <see cref="StepHeader"/> ("Step n of m")
/// and <see cref="StepEnd"/> in one card, Back quiet at the left and Next at the right on one line at every width.
/// </summary>
public sealed class SetupStepPattern(int n, int of, string nameKey, string titleKey, IReadOnlyList<IComponent> fields, string action, string? backHref, string nextKey = "common.next") : IComponent
{
    public Error? Problem { get; init; }

    public void Write(ref Html h)
    {
        const string id = "pattern-step-form";
        IComponent end = new StepEnd(
            backHref is null ? new Text("") : new LinkButton(backHref, "common.back", ButtonKind.Quiet) { IconName = Ic.Left },
            new Button(nextKey, ButtonKind.Primary) { FormId = id, IconName = Ic.Right });
        new StepCard(new StepHeader(n, of, nameKey), titleKey, Problem, new Form(action, [.. fields]) { Id = id }, end).Write(ref h);
    }
}
