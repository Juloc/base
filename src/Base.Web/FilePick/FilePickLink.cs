using Base.Ui;

namespace Base.Web;

/// <summary>
/// What the file pick of this app can use, answered from memory (decision 876): registered only for an app that sets <see cref="BaseAppOptions.FilePick"/>. The page pipeline hands it to the components as <see cref="IFilePickView"/>, so a
/// <c>FilePick.Field</c> knows while it writes whether the app has the dialog page.
/// </summary>
internal sealed class FilePickLink : IFilePickView
{
    public bool Enabled => true;
}
