using Base.Service;

namespace Base.Ui;

/// <summary>An option of a <see cref="PictureChoice"/>: the value it posts, its name (words of the data) and the address of its picture, a path of THIS server.</summary>
public readonly record struct PictureOption(string Value, string Name, string Picture);

/// <summary>
/// A choice with pictures (decision 935): a radio group of small pictures with a name, up to about a dozen (a subject, a notebook). On a wide screen they wrap, on a phone they swipe sideways and the chosen one is brought into view (<c>PictureChoice.js</c>).
/// Real radios, so the arrows, a screen reader and the post work; without script the radios show beside the pictures and everything wraps. A picture that is not a path of this server throws (the check of <see cref="AppLead"/>).
/// </summary>
public sealed class PictureChoice(string name, string labelKey, FormState state, PictureOption[] options, string start = "") : IComponent
{
    public void Write(ref Html h)
    {
        foreach (var o in options)
            if (!RequestChecks.IsOwnImagePath(o.Picture)) throw new ArgumentException("A picture of a choice is a path of this server.", nameof(options));
        h.Use("c/PictureChoice.js");
        var chosen = state.ValueIn(h.FormId, name, start);
        var error = state.Error(name);
        var id = "f-" + name;
        FieldFrame.Begin(ref h, error);
        h.Open(Tag.Span); h.Class("field-label"u8); h.T(labelKey); h.Close(Tag.Span);
        h.Open(Tag.BPicks); h.Class("picpicks"u8); h.Set(Attr.Role, "radiogroup"); h.AttrT(Attr.AriaLabel, labelKey);
        FieldFrame.Described(ref h, id, null, error);
        for (var i = 0; i < options.Length; i++)
        {
            ref readonly var o = ref options[i];
            h.Open(Tag.Label); h.Class("picpick"u8);
            h.Open(Tag.Input); h.Set(Attr.Type, "radio"); h.Set(Attr.NameOf, name); h.Set(Attr.Value, o.Value); if (o.Value == chosen) h.Flag(Attr.Checked); state.WhenAttr(ref h, name, o.Value);
            if (i == 0 && error is not null && state.ClaimFocus()) h.Flag(Attr.Autofocus);
            h.Open(Tag.Img); h.Set(Attr.Src, o.Picture); h.Set(Attr.Alt, "");
            h.Open(Tag.Span); h.Text(o.Name); h.Close(Tag.Span);
            h.Close(Tag.Label);
        }
        h.Close(Tag.BPicks);
        FieldFrame.End(ref h, id, null, error);
    }
}
