namespace Base.Ui;

/// <summary>
/// The jump rail of the years beside a <see cref="PhotoGrid"/> (decision 920): plain links, set in at the right from 900 px and not shown below it. The <c>.page</c> that holds a rail keeps room for it, so it never covers a picture.
/// <paramref name="years"/> are label and address (checked like every address); <paramref name="current"/> is the label of the year the person is in.
/// </summary>
public sealed class YearRail(IReadOnlyList<(string Label, string Href)> years, string? current = null) : IComponent
{
    public void Write(ref Html h)
    {
        if (years.Count == 0) return;
        h.Use("c/PhotoGrid.css");
        h.Open(Tag.Nav); h.Class("year-rail"u8); h.AttrT(Attr.AriaLabel, "photo.years");
        foreach (var (label, href) in years)
        {
            h.Open(Tag.A); h.Set(Attr.Href, href);
            if (label == current) h.Set(Attr.AriaCurrent, "true");
            h.Text(label);
            h.Close(Tag.A);
        }
        h.Close(Tag.Nav);
    }
}
