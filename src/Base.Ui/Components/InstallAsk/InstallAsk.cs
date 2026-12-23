namespace Base.Ui;

/// <summary>
/// Asks once whether the app shall be installed (decision 970): its own window without tabs and address bar, in which a browser also leaves keys like Ctrl+W to the page. Hidden until the browser offers it (<c>beforeinstallprompt</c>:
/// Chrome and Edge, not installed yet), never in a frame, in the installed window or on a phone. "Not now" and an installation are remembered on this device, it is never asked again. Without script it is not seen. The desk shows it with
/// <c>DeskFrame.AskInstall</c>.
/// </summary>
public sealed class InstallAsk(string name) : IComponent
{
    /// <summary>The card in place, seen at once and without its script: for the catalogue.</summary>
    public bool Still { get; init; }

    public void Write(ref Html h)
    {
        if (Still) { Card(ref h); return; }
        h.Use("c/InstallAsk.js");
        h.Open(Tag.BInstall); h.Flag(Attr.Hidden);
        h.Open(Tag.Div); h.Class("toasts"u8);
        Card(ref h);
        h.Close(Tag.Div);
        h.Close(Tag.BInstall);
    }

    private void Card(ref Html h)
    {
        h.Open(Tag.Div); h.Class("toast"u8); h.Class("still"u8); h.Class("info"u8); h.Set(Attr.Role, "status");
        h.Open(Tag.Span); h.Class("toast-text"u8); h.T("install.ask", ("name", name)); h.Close(Tag.Span);
        Button(ref h, "yes", "primary", "install.yes");
        Button(ref h, "no", "ghost", "install.no");
        h.Close(Tag.Div);
    }

    private static void Button(ref Html h, string act, string kind, string words)
    {
        h.Open(Tag.Button); h.Class("btn"u8); h.Class(kind); h.Class("sm"u8); h.Set(Attr.Type, "button"); h.Set(Attr.Data("act"), act); h.T(words); h.Close(Tag.Button);
    }
}
