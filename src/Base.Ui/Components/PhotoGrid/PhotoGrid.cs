namespace Base.Ui;

/// <summary>
/// One picture or video of a <see cref="PhotoGrid"/>: <paramref name="Href"/> the page of the picture, <paramref name="Src"/> its thumbnail (a path of THIS server, KIT-04), <paramref name="Alt"/> what it shows (the name of the link),
/// <paramref name="Width"/> and <paramref name="Height"/> the pixels of the picture, which give the tile its shape (0 or less: square; clamped to 0.4 up to 3).
/// </summary>
public sealed record PhotoTile(string Href, string Src, string Alt, int Width, int Height)
{
    /// <summary>A video: its length as text ("0:42"); the tile shows a play mark and it.</summary>
    public string? Length { get; init; }

    /// <summary>The tile shows a heart.</summary>
    public bool Favourite { get; init; }

    /// <summary>What a chosen tile posts (<see cref="PhotoGrid.Choose"/>); a tile without it cannot be chosen.</summary>
    public string? Value { get; init; }

    /// <summary>False while the thumbnail is not made yet: a calm placeholder of the right shape instead of a picture that cannot load (<see cref="Src"/> is then not used).</summary>
    public bool Ready { get; init; } = true;
}

/// <summary>A block of a <see cref="PhotoGrid"/>, usually a day: <paramref name="Title"/> ("Today"; null: a block without a heading, as in an album), <paramref name="Sub"/> quiet beside it, and the <paramref name="Tiles"/>.</summary>
public sealed record PhotoDay(string? Title, string? Sub, IReadOnlyList<PhotoTile> Tiles);

/// <summary>
/// Pictures by day in their real shapes (decision 920): from 900 px short days stand side by side (a day's width is one of the classes <c>ph-s3</c> to <c>ph-sfull</c>), every row is filled by the pictures' own proportions, no fixed height and no cropping beyond the step of the shape (0.05 of width to height), the last row is not stretched.
/// A tile's shape is one of the fixed classes of <c>PhotoGrid.css</c>, so no style attribute is written (CSP). The pictures are lazy. Choosing several is the mechanism of the <see cref="DayList{TRow}"/>
/// (<see cref="Selection"/>, <see cref="Choose"/>): without script a check box on every tile and the buttons under the grid send a plain form; with script "Select" shows the boxes and a bar with the count.
/// Addresses are checked when the part is made: <see cref="PhotoTile.Src"/> a path of this server, <see cref="PhotoTile.Href"/> no other scheme than http, https and mailto.
/// </summary>
public sealed class PhotoGrid : IComponent
{
    private const int MinStep = 8, MaxStep = 60;     // the shape in steps of 0.05: 0.40 to 3.00

    private const int MinSum = 3, MaxSum = 32;       // a day's width in steps of 0.5 pictures of the row height: 1.5 (room for its heading) to 16
    private const double Gap = 0.04;                 // the gap between two tiles, in row heights

    private static readonly byte[][] Sums = [.. Enumerable.Range(MinSum, MaxSum - MinSum + 1).Select(step => System.Text.Encoding.ASCII.GetBytes("ph-s" + step))];
    private static readonly byte[][] Shapes = [.. Enumerable.Range(MinStep, MaxStep - MinStep + 1).Select(step => System.Text.Encoding.ASCII.GetBytes("ph-r" + step * 5))];
    private static readonly Attr Loading = Attr.Of("loading"), Decoding = Attr.Of("decoding");
    private readonly IReadOnlyList<PhotoDay> _days;

    public PhotoGrid(IReadOnlyList<PhotoDay> days)
    {
        foreach (var day in days)
            foreach (var tile in day.Tiles)
            {
                if (string.IsNullOrWhiteSpace(tile.Alt)) throw new ArgumentException("Every picture has a text that says what it shows.", nameof(days));
                if (!Html.IsSafeUrl(tile.Href)) throw new ArgumentException("The page of a picture has a scheme that is not allowed (only relative, http, https and mailto).", nameof(days));
                if (tile.Ready && !Base.Service.RequestChecks.IsOwnImagePath(tile.Src)) throw new ArgumentException("A thumbnail is a path of this server (KIT-04).", nameof(days));
            }
        _days = days;
    }

    /// <summary>Choosing several tiles and acting on them, made with <see cref="Choose"/>.</summary>
    public TableSelection<PhotoTile>? Selection { get; init; }

    /// <summary>Leaves the grid's own "Select" button out: the page offers a <see cref="DaySelectButton"/> named like <see cref="Id"/>.</summary>
    public bool SelectInBar { get; init; }

    /// <summary>The start of the ids of the headings (two grids on one page need two).</summary>
    public string Id { get; init; } = "photos";

    /// <summary>The selection of a grid: the chosen tiles post their <see cref="PhotoTile.Value"/> as <paramref name="name"/> and the pressed action as <c>do</c> to <paramref name="action"/>.</summary>
    public static TableSelection<PhotoTile> Choose(string action, string name, params BulkAction[] actions) =>
        new(action, name, static (ref Html h, PhotoTile tile) => h.Set(Attr.Value, tile.Value!), actions) { Choosable = static tile => tile.Value is not null };

    /// <summary>The class that gives a picture of these pixels its shape.</summary>
    internal static ReadOnlySpan<byte> Shape(int width, int height) => Shapes[Step(width, height) - MinStep];

    private static int Step(int width, int height) =>
        width <= 0 || height <= 0 ? 20 : (int)Math.Clamp(Math.Round(20d * width / height, MidpointRounding.AwayFromZero), MinStep, MaxStep);

    /// <summary>The class that gives a day its width on a wide screen: the shapes of its tiles and the gaps between them, rounded up to a step; more than the widest row is the whole width.</summary>
    internal static ReadOnlySpan<byte> Sum(IReadOnlyList<PhotoTile> tiles)
    {
        var sum = -Gap;
        foreach (var tile in tiles) sum += Step(tile.Width, tile.Height) / 20d + Gap;
        var step = (int)Math.Ceiling(sum * 2);
        return step > MaxSum ? "ph-sfull"u8 : Sums[Math.Max(step, MinSum) - MinSum];
    }

    public void Write(ref Html h)
    {
        if (_days.Count == 0) return;
        h.Use("c/PhotoGrid.css");
        var formId = Selection?.FormId;
        if (Selection is { } choose)
        {
            Form.Begin(ref h, choose.Action, "", formId); h.Close(Tag.Form);
            h.Use("c/DayList.js");
        }
        var root = Selection is null ? Tag.Div : Tag.BDays;
        h.Open(root); h.Class("photo-grid"u8);
        if (Selection is not null)
        {
            h.Class("has-select"u8);
            if (SelectInBar) h.Set(Attr.Id, Id);
            h.Set(Attr.Role, "region"); h.AttrT(Attr.AriaLabel, "photo.grid");
            DayChoosing.Words(ref h);
            if (!SelectInBar) DayChoosing.SelectButton(ref h);
        }
        for (var d = 0; d < _days.Count; d++) WriteDay(ref h, _days[d], d, formId);
        if (Selection is { } bulk) DayChoosing.BulkButtons(ref h, bulk.Actions, formId!);
        h.Close(root);
    }

    private void WriteDay(ref Html h, PhotoDay day, int index, string? formId)
    {
        h.Open(Tag.Section); h.Class("ph-day"u8); h.Class(Sum(day.Tiles));
        if (day.Title is { } title)
        {
            var id = Id + "-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            h.Set(Attr.AriaLabelledBy, id);
            h.Open(Tag.H2); h.Class("ph-head"u8); h.Set(Attr.Id, id); h.Text(title);
            if (day.Sub is { } sub) { h.Text(" "); h.Open(Tag.Span); h.Class("ph-sub"u8); h.Text(sub); h.Close(Tag.Span); }
            h.Close(Tag.H2);
        }
        h.Open(Tag.Ul); h.Class("ph-rows"u8);
        foreach (var tile in day.Tiles) WriteTile(ref h, tile, formId);
        h.Close(Tag.Ul);
        h.Close(Tag.Section);
    }

    private void WriteTile(ref Html h, PhotoTile tile, string? formId)
    {
        h.Open(Tag.Li); h.Class("ph-item"u8); h.Class(Shape(tile.Width, tile.Height));
        if (Selection is { } choose && choose.Choosable?.Invoke(tile) != false)
        {
            h.Open(Tag.Span); h.Class("day-check"u8);
            h.Open(Tag.Input); h.Class("t-check"u8); h.Set(Attr.Type, "checkbox"); h.Set(Attr.NameOf, choose.Name); choose.Value(ref h, tile); h.Set(Attr.FormId, formId!); h.Set(Attr.AriaLabel, tile.Alt);
            h.Close(Tag.Span);
        }
        h.Open(Tag.A); h.Class("ph-link"u8); h.Set(Attr.Href, tile.Href);
        if (tile.Ready)
        {
            var (width, height) = tile.Width > 0 && tile.Height > 0 ? (tile.Width, tile.Height) : (1, 1);
            h.Open(Tag.Img); h.Class("ph-img"u8); h.Set(Attr.Src, tile.Src); h.Set(Attr.Alt, tile.Alt);
            h.Set(Attr.Width, width.ToString(System.Globalization.CultureInfo.InvariantCulture)); h.Set(Attr.Height, height.ToString(System.Globalization.CultureInfo.InvariantCulture));
            h.Set(Loading, "lazy"); h.Set(Decoding, "async");
            h.Close(Tag.Img);
        }
        else
        {
            h.Open(Tag.Span); h.Class("ph-wait"u8); h.Set(Attr.Role, "img"); h.Set(Attr.AriaLabel, tile.Alt); h.Close(Tag.Span);
        }
        if (tile.Favourite)
        {
            h.Open(Tag.Span); h.Class("ph-fav"u8); Icon.Write(ref h, "heart", null, true);
            h.Open(Tag.Span); h.Class("sr-only"u8); h.T("photo.favourite"); h.Close(Tag.Span);
            h.Close(Tag.Span);
        }
        if (tile.Length is { } length)
        {
            h.Open(Tag.Span); h.Class("ph-mark"u8); Icon.Write(ref h, "play", null, true);
            h.Open(Tag.Span); h.Class("sr-only"u8); h.T("photo.video"); h.Close(Tag.Span);
            h.Text(length);
            h.Close(Tag.Span);
        }
        h.Close(Tag.A);
        h.Close(Tag.Li);
    }
}
