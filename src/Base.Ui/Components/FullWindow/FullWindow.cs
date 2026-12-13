namespace Base.Ui;

/// <summary>
/// The button that puts ONE part of the page over the whole window and takes it back (decision 623): a terminal, a picture of a remote screen, an editor. The part is any element of the page that has an id (<paramref name="targetId"/>); while it is
/// full it carries the class <c>full-window</c> of the kit (fixed, over the bars and the pill, under the dialogs and toasts, the safe area as padding, no rounded corners). The button is a toggle (<c>aria-pressed</c>); Escape and the browser's way back
/// leave it, and the focus goes to the button and back (no trap: dialogs and menus over the part keep their focus). In a window of the desk the part fills the frame of that window. Without script the button stays hidden (PAGE-01): the part is then simply shown where it stands.
/// The sprite has no icon for it (no maximize or minimize), so the button is a word; the base does not draw one (CODE-07).
/// </summary>
/// <param name="targetId">The id of the part (an element of the same page).</param>
public sealed class FullWindowButton(string targetId) : IComponent
{
    private static readonly Attr DataFullWindow = Attr.Data("full-window"), DataEnter = Attr.Data("enter"), DataLeave = Attr.Data("leave");

    public void Write(ref Html h)
    {
        h.Use("c/FullWindow.js");
        h.Open(Tag.BFullWindow);
        h.Open(Tag.Button); h.Class("btn"u8); h.Class("sm"u8); h.Class("quiet"u8); h.Class("fw-btn"u8);
        h.Set(Attr.Type, "button"); h.Set(DataFullWindow, targetId); h.Set(Attr.AriaPressed, "false"); h.AttrT(Attr.AriaLabel, "fullwindow.enter"); h.AttrT(DataEnter, "fullwindow.enter"); h.AttrT(DataLeave, "fullwindow.leave");
        h.Flag(Attr.Hidden);       // the script shows it: without script a full window cannot be made
        h.Open(Tag.Span); h.Class("btn-text"u8); h.T("fullwindow.enter"); h.Close(Tag.Span);
        h.Close(Tag.Button);
        h.Close(Tag.BFullWindow);
    }
}
