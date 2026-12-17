using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The page patterns for editing: the form dialog (small and large) and the form page. Same rules as <c>CatalogueExamples.cs</c>.</summary>
internal static partial class CatalogueExamples
{
    [Example("Dialogs", "Form dialog", "One form in a dialog, the default for every edit. FormPage<T> is the same on a page.", typeof(FormDialog<>), typeof(FormPage<>), typeof(FormSize))]
    private static IComponent FormDialogExample()
    {
        // show
        return new FormDialog<string>("catalog.dialog.title", Here, "/base/catalog", "Milk",
            t => [new FormControl("title", "catalog.field.title", FormState.Empty, start: t)]);
        // end
    }
}
