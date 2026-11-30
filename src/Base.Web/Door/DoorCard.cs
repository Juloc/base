using System.Text;
using Base.Core;
using Base.Ui;

namespace Base.Web.Door;

/// <summary>What the door shows of the app: its name, its mark and the line under the title, made once at start from the app's options.</summary>
internal sealed class DoorBrand(BaseAppOptions options)
{
    public string Name => options.Name;

    /// <summary>The drawing of the app's icon, the parts of its glyph in <c>ui/icons.js</c> (the same as the installed app's icon).</summary>
    public string Markup { get; } = Pwa.Glyph(new UiFiles(), options.Icon);

    /// <summary>The icon of the app as a component.</summary>
    public Glyph Mark => _mark ??= new Glyph(Markup);

    private Glyph? _mark;

    /// <summary>The one line under the title: what the app is, in the language of the page; the name of the app when it says nothing (as the 0.x door did).</summary>
    public Localized Line { get; } = options.Description ?? new Localized(options.Name);
}

/// <summary>A text of the app, in the language of the page.</summary>
internal sealed class LocalizedText(Localized text) : IComponent
{
    public void Write(ref Html h) => h.Text(text.For(h.Texts.Language));
}

/// <summary>
/// The card of the door, in the look of <c>authCard()</c> of <c>ui/gate.js</c> (the same classes, so the same pictures): the mark and the name of the app, one line, the marker of
/// a setup, what the page needs. A failure that belongs to no field is written under the head, as the 0.x door wrote it. Without script, so no language or theme buttons:
/// the page follows the browser's language and the system's scheme.
/// </summary>
internal sealed class DoorCard(DoorBrand brand, string titleKey, IComponent? line, Error? problem, int step, int of, params IComponent[] body) : IComponent
{
    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("auth-card"u8);
        h.Open(Tag.Div); h.Class("auth-head"u8);
        h.Open(Tag.Span); h.Class("brand-mark"u8); brand.Mark.Write(ref h); h.Close(Tag.Span);
        h.Open(Tag.Div);
        h.Open(Tag.H1); h.Class("auth-title"u8); h.T(titleKey); h.Close(Tag.H1);
        if (line is not null) { h.Open(Tag.P); h.Class("auth-line"u8); line.Write(ref h); h.Close(Tag.P); }
        h.Close(Tag.Div);
        h.Close(Tag.Div);
        if (problem is not null)
        {
            h.Open(Tag.Div); h.Class("auth-note"u8);
            new Notice("danger", new ProblemText(problem)).Write(ref h);
            h.Close(Tag.Div);
        }
        if (of > 0) new Steps(step, of).Write(ref h);
        foreach (var part in body) part.Write(ref h);
        h.Close(Tag.Div);
    }
}

/// <summary>The words for an error that belongs to no field: its code names the text (<c>err.&lt;code&gt;</c>), a lockout says how long to wait, anything unknown says "went wrong".</summary>
internal sealed class ProblemText(Error error) : IComponent
{
    public void Write(ref Html h)
    {
        if (error.Kind == ErrorKind.TooMany && h.Texts.Has("err.too_many")) { h.T("err.too_many", ("seconds", Math.Max(1, error.RetryAfter))); return; }
        var key = "err." + error.Code;
        h.T(h.Texts.Has(key) ? key : "err.failed");
    }
}

/// <summary>The button that ends the session: a small form that posts to <c>/sign-out</c> with the session's token (SEC-04). An app puts it where its menu has "Sign out".</summary>
public sealed class SignOutButton : IComponent
{
    public void Write(ref Html h) => new Form("/sign-out", new Button("auth.sign_out", primary: false)).Write(ref h);
}

/// <summary>The grouping of a secret for reading aloud and typing: blocks of four.</summary>
internal static class Groups
{
    public static string OfFour(string secret)
    {
        var sb = new StringBuilder(secret.Length + secret.Length / 4);
        for (var i = 0; i < secret.Length; i++)
        {
            if (i > 0 && i % 4 == 0) sb.Append(' ');
            sb.Append(secret[i]);
        }
        return sb.ToString();
    }
}
