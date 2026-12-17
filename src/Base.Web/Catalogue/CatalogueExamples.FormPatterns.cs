using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The page patterns for editing: the form dialog (small and large) and the form page. Same rules as <c>CatalogueExamples.cs</c>.</summary>
internal static partial class CatalogueExamples
{
    [Example("Dialogs", "Form dialog", "The pattern for adding and editing: one form in a small dialog, the default for every edit. The page gives the model and the fields (keys and rules); the pattern gives the one column, the foot (Cancel, then the main button), the form's id and the hidden fields (a version). Delete stands apart at the left through Start. Problems of the logic stand at their field. For long work the same fields go on a page of their own with FormPage<T>: its Into(page) sets the title, the way back, one narrow column and the one save in the page head.", typeof(FormDialog<>), typeof(FormPage<>), typeof(FormSize))]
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

    [Example("Dialogs", "Large form dialog", "The same pattern in the large size (940 px) for a whole definition; the fields may stand in two columns (DialogCols). On a phone it is like every dialog.", typeof(FormDialog<>), typeof(FormSize))]
    private static IComponent FormDialogLargeExample()
    {
        // show
        return new FormDialog<string>("catalog.formdialog.title_large", Here, "/base/catalog", "web",
            name => [new FormControl("title", "catalog.field.title", FormState.Empty, start: name), new FormControl("note", "catalog.formdialog.note", FormState.Empty, ControlKind.Multiline)])
        {
            Size = FormSize.Large,
            SubmitKey = "catalog.formdialog.create",
            SubmitIcon = Ic.Plus,
        };
        // end
    }
}
