namespace Base.Ui;

/// <summary>
/// Keeps the screen on while its page is open (the screen Wake Lock API, decision 931): for a cooking page or a <see cref="StepStage"/>. The small tag "Screen stays on" (a <see cref="Badge"/>) shows only while the lock is really held;
/// without script, without the API or when the browser refuses, nothing shows and nothing fails. The lock is asked again when the page is visible again and released when the page is left.
/// </summary>
public sealed class KeepAwake : IComponent
{
    public void Write(ref Html h)
    {
        h.Use("c/KeepAwake.js");
        h.Open(Tag.BKeepAwake); h.Class("keep-awake"u8);
        h.Open(Tag.Span); h.Class("awake-tag"u8); h.Flag(Attr.Hidden);
        new Badge("keepawake.on", BadgeKind.Neutral) { IconName = Ic.Sun }.Write(ref h);
        h.Close(Tag.Span);
        h.Close(Tag.BKeepAwake);
    }
}
