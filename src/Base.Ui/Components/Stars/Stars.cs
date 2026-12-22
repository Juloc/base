using System.Globalization;

namespace Base.Ui;

/// <summary>
/// Five stars in one row that show a rating of 1 to 5, read only. A screen reader hears the words once ("4 of 5 stars"); the stars themselves are decoration. <c>0</c> is "not rated" and writes nothing.
/// The form field is <see cref="FormStars"/>.
/// </summary>
public sealed class Stars : IComponent
{
    private readonly int _value;

    public Stars(int value)
    {
        Check(value, nameof(value));
        _value = value;
    }

    internal static void Check(int value, string name)
    {
        if (value is < 0 or > 5) throw new ArgumentOutOfRangeException(name, "A rating is 0 (none) to 5 stars.");
    }

    public void Write(ref Html h)
    {
        if (_value == 0) return;
        h.Open(Tag.Span); h.Class("stars"u8); h.Set(Attr.Role, "img"); h.AttrT(Attr.AriaLabel, "stars.of_five", ("n", _value.ToString(CultureInfo.InvariantCulture)));
        for (var i = 1; i <= 5; i++) { h.Open(Tag.Span); h.Class("star"u8); if (i <= _value) h.Class("on"u8); h.Set(Attr.AriaHidden, "true"); Icon.Write(ref h, Ic.Star); h.Close(Tag.Span); }
        h.Close(Tag.Span);
    }
}

/// <summary>
/// A rating of 0 to 5 in a form: five stars in one row and, after them, "no rating" (the way back), all native radio buttons of one name, so it works without script and with the arrow keys. It posts <c>0</c> to <c>5</c>
/// (read it with <see cref="Parse"/>). The value is what was entered, else <paramref name="start"/>; an error of the field shows under it like every other field's.
/// </summary>
public sealed class FormStars(string name, string labelKey, FormState state, int start = 0) : IComponent
{
    private static readonly string[] Values = ["0", "1", "2", "3", "4", "5"];

    /// <summary>What was posted: <c>1</c> to <c>5</c>; anything else (also nothing) is 0, no rating.</summary>
    public static int Parse(string? posted) => posted switch { "1" => 1, "2" => 2, "3" => 3, "4" => 4, "5" => 5, _ => 0 };

    public void Write(ref Html h)
    {
        Stars.Check(start, nameof(start));
        var id = "f-" + name;
        var error = state.Error(name);
        var chosen = Parse(state.ValueIn(h.FormId, name, Values[start]));
        var focus = error is not null && state.ClaimFocus();
        FieldFrame.Begin(ref h, error);
        h.Open(Tag.Span); h.Class("field-label"u8); h.T(labelKey); h.Close(Tag.Span);
        h.Open(Tag.Div); h.Class("stars-pick"u8); h.Set(Attr.Role, "radiogroup"); h.AttrT(Attr.AriaLabel, labelKey);
        FieldFrame.Described(ref h, id, null, error);
        h.Open(Tag.Span); h.Class("stars-set"u8);
        for (var i = 1; i <= 5; i++)
        {
            h.Open(Tag.Label); h.Class("star"u8);
            Radio(ref h, i, chosen == i, focus && chosen == i);
            h.AttrT(Attr.AriaLabel, "stars.of_five", ("n", Values[i]));
            h.Close(Tag.Input);
            Icon.Write(ref h, Ic.Star);
            h.Close(Tag.Label);
        }
        h.Close(Tag.Span);
        h.Open(Tag.Label); h.Class("star-none"u8); h.AttrT(Attr.Title, "stars.none");
        Radio(ref h, 0, chosen == 0, focus && chosen == 0);
        h.AttrT(Attr.AriaLabel, "stars.none");
        h.Close(Tag.Input);
        Icon.Write(ref h, Ic.X);
        h.Close(Tag.Label);
        h.Close(Tag.Div);
        FieldFrame.End(ref h, id, null, error);
    }

    private void Radio(ref Html h, int value, bool on, bool focus)
    {
        h.Open(Tag.Input); h.Set(Attr.Type, "radio"); h.Set(Attr.NameOf, name); h.Set(Attr.Value, Values[value]);
        if (on) h.Flag(Attr.Checked);
        if (focus) h.Flag(Attr.Autofocus);
    }
}
