namespace Base.Ui;

/// <summary>The buttons at the foot of a form or a card (<c>form-actions</c>): at the right, wrapping when they do not fit. <c>new Form(action, fields, new FormActions(Button.Primary("common.save")))</c>.</summary>
public sealed class FormActions(params IComponent[] buttons) : IComponent
{
    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("form-actions"u8);
        foreach (var b in buttons) b.Write(ref h);
        h.Close(Tag.Div);
    }
}
