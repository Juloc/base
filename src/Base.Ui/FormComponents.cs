namespace Base.Ui;

/// <summary>
/// A form that is sent by the browser itself: method post, and a hidden field with the session's token (SEC-04), which the server compares before it
/// runs anything. No script sends or checks it (PAGE-01). The children are laid out in a column.
/// </summary>
public sealed class Form(string action, params IComponent[] children) : IComponent
{
    /// <summary>The layout class of the form: <c>stack</c> (a column) by default; the door's forms use <c>auth-form</c>.</summary>
    public string Layout { get; init; } = "stack";

    public void Write(ref Html h)
    {
        h.Open(Tag.Form); h.Class(Layout); h.Set(Attr.Method, "post"); h.Set(Attr.Action, action);
        if (h.FormToken is { } token)
        {
            h.Open(Tag.Input); h.Set(Attr.Type, "hidden"); h.Set(Attr.NameOf, "_token"); h.Set(Attr.Value, token);
        }
        foreach (var child in children) child.Write(ref h);
        h.Close(Tag.Form);
    }
}

/// <summary>The kind of control of a <see cref="FormControl"/>.</summary>
public enum ControlKind { Text, Multiline, Password }

/// <summary>
/// A field of a form, named FormControl because the rule test of the error codes reads every call of a method ending in Field as an error code: the label ABOVE its control (FORM-01), the control, and under it the error in words (FORM-02). The value is what the person entered when the
/// page answers a failed post, else the starting value. The error comes from the same state, so every wrong field of one post shows at once.
/// </summary>
public sealed class FormControl : IComponent
{
    private readonly string _name, _labelKey, _id, _start;
    private readonly FormState _state;
    private readonly ControlKind _kind;
    private readonly int _maxLength;
    private bool _labelHidden, _required, _echo = true, _raw, _autofocus;
    private string? _placeholderKey, _autocomplete, _inputmode, _class, _capitalize;

    /// <param name="name">The name of the field in the post.</param>
    /// <param name="labelKey">The text key of the label.</param>
    /// <param name="state">The state of the form (<c>Page.Form</c>).</param>
    /// <param name="maxLength">The longest text the server takes, also given to the browser; 0 for no hint.</param>
    /// <param name="start">The value shown when nothing was entered yet.</param>
    public FormControl(string name, string labelKey, FormState state, ControlKind kind = ControlKind.Text, int maxLength = 0, string start = "")
    {
        _name = name;
        _labelKey = labelKey;
        _state = state;
        _kind = kind;
        _maxLength = maxLength;
        _start = start;
        _id = "f-" + name;
    }

    /// <summary>
    /// The label is only for screen readers and the field shows it as its placeholder (FORM-01 as the door has always done it); <paramref name="placeholderKey"/> names a longer
    /// text for the placeholder (an example of what to type).
    /// </summary>
    public FormControl LabelHidden(string? placeholderKey = null) { _labelHidden = true; _placeholderKey = placeholderKey ?? _labelKey; return this; }

    /// <summary>What the browser may fill in (<c>autocomplete</c>) and which keyboard a phone shows (<c>inputmode</c>).</summary>
    public FormControl Hints(string? autocomplete = null, string? inputmode = null) { _autocomplete = autocomplete; _inputmode = inputmode; return this; }

    /// <summary>A name, a code: no capital letter on its own (or the given mode, <c>characters</c> for a code in capitals), no spell check.</summary>
    public FormControl Raw(string capitalize = "none") { _raw = true; _capitalize = capitalize; return this; }

    /// <summary>An extra class of the input (<c>code</c>: the typed code is big and in the middle).</summary>
    public FormControl InputClass(string name) { _class = name; return this; }

    public FormControl Required() { _required = true; return this; }

    public FormControl Autofocus() { _autofocus = true; return this; }

    /// <summary>The value is never written back into the page, even when the form is shown again (a password, a code: they must be typed anew).</summary>
    public FormControl NoEcho() { _echo = false; return this; }

    public void Write(ref Html h)
    {
        var error = _state.Error(_name);
        var value = _echo ? _state.Value(_name, _start) : "";
        h.Open(Tag.Div); h.Class("field"u8); if (error is not null) h.Class("invalid"u8);
        h.Open(Tag.Label); if (_labelHidden) h.Class("sr-only"u8); h.Set(Attr.For, _id); h.T(_labelKey); h.Close(Tag.Label);
        if (_kind == ControlKind.Multiline)
        {
            h.Open(Tag.Textarea); h.Class("textarea"u8); h.Set(Attr.Id, _id); h.Set(Attr.NameOf, _name); h.Set(Attr.Rows, "4");
            Common(ref h, error);
            h.Text("\n"); // a browser drops the first line break of a textarea, so one is written that it may drop
            h.Text(value);
            h.Close(Tag.Textarea);
        }
        else
        {
            h.Open(Tag.Input); h.Class("input"u8); if (_class is not null) h.Class(_class);
            h.Set(Attr.Id, _id); h.Set(Attr.NameOf, _name); h.Set(Attr.Type, _kind == ControlKind.Password ? "password" : "text");
            h.Set(Attr.Value, value);
            Common(ref h, error);
            h.Close(Tag.Input);
        }
        if (error is not null)
        {
            var key = "form.error." + error;
            if (!h.Texts.Has(key)) key = "form.error.invalid";
            h.Open(Tag.P); h.Class("field-error"u8); h.Set(Attr.Id, _id + "-error"); h.T(key); h.Close(Tag.P);
        }
        h.Close(Tag.Div);
    }

    private void Common(ref Html h, string? error)
    {
        if (_placeholderKey is not null) h.AttrT(Attr.Placeholder, _placeholderKey);
        if (_autocomplete is not null) h.Set(Attr.Autocomplete, _autocomplete);
        if (_inputmode is not null) h.Set(Attr.Inputmode, _inputmode);
        if (_raw) { h.Set(Attr.Autocapitalize, _capitalize!); h.Set(Attr.Spellcheck, "false"); }
        if (_required) h.Flag(Attr.Required);
        if (_autofocus) h.Flag(Attr.Autofocus);
        if (_maxLength > 0) h.Set(Attr.Maxlength, _maxLength.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (error is not null) { h.Set(Attr.AriaInvalid, "true"); h.Set(Attr.AriaDescribedBy, _id + "-error"); }
    }
}

/// <summary>A button that sends its form. The label is a text key; <paramref name="primary"/> is the accent look.</summary>
public sealed class Button(string labelKey, bool primary = true) : IComponent
{
    /// <summary>The full-width button of the door (<c>wide</c>).</summary>
    public bool Wide { get; init; }

    public void Write(ref Html h)
    {
        h.Open(Tag.Button); h.Class("btn"u8); if (primary) h.Class("primary"u8); if (Wide) h.Class("wide"u8);
        h.Set(Attr.Type, "submit");
        h.T(labelKey);
        h.Close(Tag.Button);
    }
}

/// <summary>
/// The short line a page shows once after an action ("Saved"). It is a text KEY the previous request left in a short-lived cookie; a key that is not a
/// known text writes nothing. The page pipeline places it, a page does not.
/// </summary>
public sealed class Hint(string? key) : IComponent
{
    public void Write(ref Html h)
    {
        if (key is null || !h.Texts.Has(key)) return;
        h.Open(Tag.Div); h.Class("toast"u8); h.Class("ok"u8); h.Set(Attr.Role, "status");
        h.Open(Tag.Span); h.Class("toast-text"u8); h.T(key); h.Close(Tag.Span);
        h.Close(Tag.Div);
    }
}
