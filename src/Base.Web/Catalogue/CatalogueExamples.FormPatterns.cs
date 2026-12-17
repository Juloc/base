using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The page patterns for editing: the form dialog (small and large) and the form page. Same rules as <c>CatalogueExamples.cs</c>.</summary>
internal static partial class CatalogueExamples
{
    [Example("Dialogs", "Form dialog", "One form in a dialog, the default for every edit: the page gives the model and the fields, the pattern the column, the foot and the form id. FormSize.Large, Start (Delete) and Hidden are options; FormPage<T> is the same on a page of its own.", typeof(FormDialog<>), typeof(FormPage<>), typeof(FormSize))]
    private static IComponent FormDialogExample()
    {
        // show
        return new FormDialog<string>("catalog.formdialog.title", Here, "/base/catalog", "Buy milk",
            title => [new FormControl("title", "catalog.field.title", FormState.Empty, start: title)]);
        // end
    }
}
