using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The page patterns for editing: the form dialog (small and large) and the form page. Same rules as <c>CatalogueExamples.cs</c>.</summary>
internal static partial class CatalogueExamples
{
    [Example("Dialogs", "Form dialog", "The pattern for adding and editing: one form in a dialog, the default for every edit. The page gives the model and the fields; the pattern gives the one column, the foot (Cancel, then the main button), the form id and the hidden fields. Size = FormSize.Large is the large dialog. Start holds Delete. FormPage<T> is the same on a page of its own.", typeof(FormDialog<>), typeof(FormPage<>), typeof(FormSize))]
    private static IComponent FormDialogSmallExample()
    {
        // show
        return new FormDialog<string>("catalog.formdialog.title", Here, "/base/catalog", "Buy milk",
            title => [new FormControl("title", "catalog.field.title", FormState.Empty, start: title), new FormControl("note", "catalog.formdialog.note", FormState.Empty, ControlKind.Multiline)])
        {
            Hidden = [("version", "3")],
            Start = [new LinkButton("/base/catalog", "common.delete", ButtonKind.QuietDanger) { IconName = Ic.Trash }],
        };
        // end
    }
}
