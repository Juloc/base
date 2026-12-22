using Base.Core;
using Base.Service;

namespace Base.Ui;

/// <summary>
/// The line a person types one sentence into (decision 932; the owner's approved draft for school tasks): a <see cref="MarkedField"/> with its add key on one raised line, below it the plate with what was
/// understood (<see cref="SentencePlate"/>) and "Change", which posts the same text to the app's dialog. It is one plain form to <paramref name="action"/>: Enter adds. The app's page after the add sets
/// <see cref="Autofocus"/>, so the next sentence can be typed at once.
/// <para>
/// One reader, on the server (<see cref="SentenceReader"/>): the script (<c>&lt;b-sentence&gt;</c>) posts the form to <see cref="ReadPath"/> a quarter second after typing stops and takes the plate from the
/// answer, a page that holds one <see cref="SentencePlate"/>; the plate carries the places of the understood words, which the field marks. Without script nothing is read while typing: Enter adds, and
/// "Change" (there as soon as something is typed) opens the app's dialog as a page.
/// </para>
/// </summary>
public sealed class SentenceField(string name, string labelKey, string action, FormState? state = null) : IComponent
{
    private string? _id;

    /// <summary>The id of the field; default <c>f-&lt;name&gt;</c>. The form's id is this and <c>-form</c>.</summary>
    public string Id { get => _id ?? "f-" + name; init => _id = value; }

    /// <summary>The path the script posts the form to for the plate; null: nothing is read while typing. The app answers with <see cref="PageResult.Render"/> of a page holding a <see cref="SentencePlate"/>.</summary>
    public string? ReadPath { get; init; }

    /// <summary>The path "Change" posts the form to (the app's dialog, filled from the text); null: no such key.</summary>
    public string? ChangePath { get; init; }

    public string? PlaceholderKey { get; init; }

    /// <summary>The most characters the field takes.</summary>
    public int MaxLength { get; init; } = 300;

    public bool Autofocus { get; init; }

    /// <summary>Fields that travel with every post (where to go back to).</summary>
    public (string Name, string Value)[] Fields { get; init; } = [];

    /// <summary>What the plate shows before anything is typed: the reading of a text the page writes back (after a mistake).</summary>
    public SentencePlate? Plate { get; init; }

    public void Write(ref Html h)
    {
        h.Use("c/SentenceField.js");
        h.Open(Tag.BSentence); h.Class("sentence"u8);
        if (ReadPath is not null) h.Set(Attr.Data("read"), Local(ReadPath));
        new Form(action, new Body(this, name, labelKey, state)) { Id = Id + "-form", Layout = "sf-form" }.Write(ref h);
        h.Close(Tag.BSentence);
    }

    internal static string Local(string path) => RequestChecks.IsLocalPath(path) ? path : throw new ArgumentException("A path of this server.", nameof(path));

    private sealed class Body(SentenceField f, string name, string labelKey, FormState? state) : IComponent
    {
        public void Write(ref Html h)
        {
            foreach (var (n, v) in f.Fields) new HiddenField(n, v).Write(ref h);
            h.Open(Tag.Div); h.Class("sf-line"u8);
            new MarkedField(name, labelKey, state) { Id = f.Id, PlaceholderKey = f.PlaceholderKey ?? "sentencefield.placeholder", MaxLength = f.MaxLength, Required = true, Autofocus = f.Autofocus }.Write(ref h);
            new Button("sentencefield.add", ButtonKind.Primary) { IconName = Ic.Plus, IconOnly = true }.Write(ref h);
            h.Close(Tag.Div);
            if (f.Plate is null && f.ChangePath is null && f.ReadPath is null) return;
            h.Open(Tag.Div); h.Class("sf-plate"u8); if (f.ChangePath is null) h.Class("sf-only-said"u8);
            h.Open(Tag.Div); h.Class("sf-slot"u8); h.Set(Attr.Data("live"), ""); (f.Plate ?? new SentencePlate(null)).Write(ref h); h.Close(Tag.Div);
            if (f.ChangePath is { } change)
            {
                h.Use("c/DialogHost.js");
                h.Open(Tag.Button); h.Class("btn"u8); h.Class("sm"u8); h.Class("sf-change"u8); h.Set(Attr.Type, "submit"); h.Set(Attr.FormAction, Local(change)); h.Flag(Attr.DataDialog);
                Icon.Write(ref h, Ic.Edit);
                h.Open(Tag.Span); h.T("sentencefield.change"); h.Close(Tag.Span);
                h.Close(Tag.Button);
            }
            h.Close(Tag.Div);
        }
    }
}

/// <summary>A short mark beside what was understood (the kind of a task, a repeat): the app's own words.</summary>
public sealed record PlateBadge(string Text, string? IconName = null);

/// <summary>
/// What was understood of a sentence: a picture or icon, the title, one line (the app's <see cref="Lead"/>, the day in words, the times, the place, the app's <see cref="Note"/>) and badges. The day, times and
/// place are taken from the reading; an app may put its own day in (the next lesson of a subject) and say so in the note. It carries the places of the understood words for the field's marks.
/// </summary>
public sealed class SentencePlate(Sentence? read) : IComponent
{
    public DateOnly? Day { get; init; } = read?.Day;

    /// <summary>A path of this server to a small picture (a subject's cover); else <see cref="IconName"/>.</summary>
    public string? PictureSrc { get; init; }

    public string? IconName { get; init; }
    public string? Lead { get; init; }
    public string? Note { get; init; }
    public IReadOnlyList<PlateBadge> Badges { get; init; } = [];

    public void Write(ref Html h)
    {
        h.Open(Tag.Div); h.Class("sf-said"u8);
        if (read is null) { h.Close(Tag.Div); return; }
        h.Set(Attr.Data("spans"), string.Join(',', read.Finds.Select(x => x.From + ":" + x.Length)));
        if (PictureSrc is not null) { h.Open(Tag.Img); h.Class("sf-picture"u8); h.Set(Attr.Src, SentenceField.Local(PictureSrc)); h.Set(Attr.Alt, ""); }
        else if (IconName is not null) Icon.Write(ref h, IconName);
        h.Open(Tag.Span); h.Class("sf-what"u8);
        h.Open(Tag.Strong); h.Text(read.Title.Length > 0 ? read.Title : "…"); h.Close(Tag.Strong);
        h.Open(Tag.Span); h.Class("sf-when"u8);
        var first = true;
        if (Lead is not null) { h.Text(Lead); first = false; }
        if (Day is { } day) { Dot(ref h, ref first); h.ShortDate(day); }
        if (read.Start is { } start)
        {
            Dot(ref h, ref first);
            h.Text(start.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture));
            if (read.End is { } end) { h.Text("–"); h.Text(end.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)); }
        }
        if (read.Place is not null) { Dot(ref h, ref first); h.Text(read.Place); }
        if (Note is not null) { Dot(ref h, ref first); h.Text(Note); }
        h.Close(Tag.Span);
        h.Close(Tag.Span);
        foreach (var badge in Badges)
        {
            h.Open(Tag.Span); h.Class("badge"u8);
            if (badge.IconName is not null) Icon.Write(ref h, badge.IconName);
            h.Text(badge.Text);
            h.Close(Tag.Span);
        }
        h.Close(Tag.Div);
    }

    private static void Dot(ref Html h, ref bool first)
    {
        if (!first) h.Text(" · ");
        first = false;
    }
}
