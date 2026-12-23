using System.Globalization;

namespace Base.Ui;

/// <summary>
/// One entry of a day of a <see cref="DayBoard"/>: the icon and tone of its round tile (as <see cref="Lead"/>: <c>f</c>, <c>c</c>, <c>d</c>, a category <c>cat-0</c> to <c>cat-9</c>, or null), its title (at most two lines), a line under it
/// (one line, or null) and the page it leads to (or null).
/// </summary>
public sealed record BoardItem(string Icon, string? Tone, string Title, string? Line = null, string? Href = null)
{
    /// <summary>A small picture of this server that stands where the icon would (a dish); a path of this server, else an exception when the board is written.</summary>
    public string? Picture { get; init; }

    /// <summary>Which day of an entry over several days this is; from the second day on it is drawn quieter and says so in words.</summary>
    public BoardPart? Part { get; init; }
}

/// <summary>Day <see cref="Number"/> of <see cref="Of"/> of an entry over several days.</summary>
public readonly record struct BoardPart(int Number, int Of);

/// <summary>
/// The entries of a day that belong together (a slot, a meal), under a small title (null or empty: no title). <see cref="Numbered"/> says that their order counts: the day that stands large (<see cref="DayBoard.Focus"/>) numbers them.
/// With <see cref="AddHref"/> the group can get a new entry: an empty group is a quiet plus, a filled one has a small plus at its end; a group without entries and without it is left out.
/// </summary>
public sealed record BoardGroup(string? Title, IReadOnlyList<BoardItem> Items)
{
    public bool Numbered { get; init; }

    /// <summary>Where a new entry of this group starts; null: no plus.</summary>
    public string? AddHref { get; init; }

    /// <summary>What a screen reader hears for the plus ("Add a dinner on Monday"); null: the word for adding, the group's title and the day.</summary>
    public string? AddLabel { get; init; }
}

/// <summary>One day of a <see cref="DayBoard"/>: its date and its groups.</summary>
public sealed record BoardDay(DateOnly Date, IReadOnlyList<BoardGroup> Groups)
{
    /// <summary>The page of the day; null: the day cannot be opened.</summary>
    public string? Href { get; init; }

    /// <summary>Whether this is today. Null (the usual): the date is compared with today in the person's zone; a page sets it only for a picture with a fixed moment.</summary>
    public bool? Today { get; init; }
}

/// <summary>
/// The days of a week side by side with their entries (<c>dboard</c>, decision 934): from 900 px one set-in tray per day with raised entries, as many equally wide columns as days (1 to 7; further days wrap); on a phone the days stand under each other
/// and fold (the browser's <c>details</c>, no script): today is open, every other day is one low row. With <see cref="Focus"/> one day stands large and the others beside it: from 1800 px as trays, two side by side, below that as one row
/// per day (weekday, number, titles), which on a phone stand under the large day. It has no head of its own: the week is chosen by the part above it (<see cref="PeriodStepper"/> with <see cref="PeriodKind.Week"/>).
/// </summary>
public sealed class DayBoard(IReadOnlyList<BoardDay> days) : IComponent
{
    /// <summary>The day that stands large; null, or a date that is not one of the days, gives the plain week.</summary>
    public DateOnly? Focus { get; init; }

    private static readonly Attr DateTimeAttr = Attr.Of("datetime");
    private static readonly string[] WeekdayKeys = ["fmt.weekday.1", "fmt.weekday.2", "fmt.weekday.3", "fmt.weekday.4", "fmt.weekday.5", "fmt.weekday.6", "fmt.weekday.7"];
    private static readonly string[] MonthKeys = ["fmt.month.1", "fmt.month.2", "fmt.month.3", "fmt.month.4", "fmt.month.5", "fmt.month.6", "fmt.month.7", "fmt.month.8", "fmt.month.9", "fmt.month.10", "fmt.month.11", "fmt.month.12"];
    private static readonly string[] CountClasses = ["db-n1", "db-n1", "db-n2", "db-n3", "db-n4", "db-n5", "db-n6", "db-n7"];

    private enum Form { Fold, Tray, Large }

    public void Write(ref Html h)
    {
        h.Use("c/DayBoard.css");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(h.Context.Now, h.Context.Zone).DateTime);
        foreach (var d in days) if (d.Today == true) { today = d.Date; break; }     // a fixed picture: "over" is counted from its today
        BoardDay? large = null;
        if (Focus is { } f) foreach (var d in days) if (d.Date == f) { large = d; break; }

        h.Open(Tag.Div); h.Class("dboard"u8);
        if (large is null)
        {
            h.Class(CountClasses[Math.Clamp(days.Count, 1, 7)]);
            foreach (var d in days) WriteDay(ref h, d, today, Form.Fold);
        }
        else
        {
            h.Class("db-focus"u8);
            if (days.Count == 1) h.Class("db-alone"u8);
            WriteDay(ref h, large, today, Form.Large);
            if (days.Count > 1)
            {
                // the other days twice: as rows and as trays; the stylesheet shows one of the two by the width
                h.Open(Tag.Div); h.Class("db-rows"u8);
                foreach (var d in days) if (!ReferenceEquals(d, large)) WriteRow(ref h, d, IsToday(d, today));
                h.Close(Tag.Div);
                h.Open(Tag.Div); h.Class("db-trays"u8);
                foreach (var d in days) if (!ReferenceEquals(d, large)) WriteDay(ref h, d, today, Form.Tray);
                h.Close(Tag.Div);
            }
        }
        h.Close(Tag.Div);
    }

    private static bool IsToday(BoardDay d, DateOnly today) => d.Today ?? d.Date == today;

    private static string Weekday(DateOnly date) => WeekdayKeys[((int)date.DayOfWeek + 6) % 7];

    /// <summary>The day in words for a screen reader, after the words of a link: " Mo 16 Nov".</summary>
    private static void SpokenDay(ref Html h, DateOnly date)
    {
        h.Gap(); h.T(Weekday(date)); h.Gap(); h.Number(date.Day); h.Gap(); h.T(MonthKeys[date.Month - 1]);
    }

    private static void TodayTag(ref Html h) => Badge.Of(new TodayWord(), BadgeKind.Wait).Write(ref h);

    /// <summary>The word of the tag in an element of its own, so a narrow tray can show the clock alone.</summary>
    private sealed class TodayWord : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Span); h.Class("db-today-word"u8); h.T("fmt.today"); h.Close(Tag.Span);
        }
    }

    private static void WriteDay(ref Html h, BoardDay day, DateOnly reference, Form form)
    {
        var today = IsToday(day, reference);
        var tag = form == Form.Fold ? Tag.Details : Tag.Section;
        h.Open(tag); h.Class("db-day"u8);
        if (today) h.Class("today"u8); else if (day.Date < reference) h.Class("past"u8);
        if (form == Form.Large) h.Class("db-large"u8);
        if (form == Form.Fold && today) h.Flag(Attr.Open);

        var head = form == Form.Fold ? Tag.Summary : Tag.Div;
        h.Open(head); h.Class("db-head"u8);
        h.Open(Tag.H2); h.Class("db-date"u8);
        Span<char> iso = stackalloc char[10];
        day.Date.TryFormat(iso, out var len, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        h.Open(Tag.Time); h.Set(DateTimeAttr, iso[..len]);
        h.T(Weekday(day.Date)); h.Gap(); h.Open(Tag.B); h.Number(day.Date.Day); h.Close(Tag.B);
        h.Open(Tag.Span); h.Class("sr-only"u8); h.Gap(); h.T(MonthKeys[day.Date.Month - 1]); h.Close(Tag.Span);
        h.Close(Tag.Time);
        h.Close(Tag.H2);
        if (today) TodayTag(ref h);
        if (day.Href is { } href)
        {
            h.Open(Tag.A); h.Class("db-open"u8); h.Set(Attr.Href, href);
            Icon.Write(ref h, Ic.Right);
            h.Open(Tag.Span); h.Class("sr-only"u8); h.T("dayboard.open"); SpokenDay(ref h, day.Date); h.Close(Tag.Span);
            h.Close(Tag.A);
        }
        if (form == Form.Fold) Icon.Write(ref h, Ic.Down, "db-fold");
        h.Close(head);

        h.Open(Tag.Div); h.Class("db-body"u8);
        var any = false;
        foreach (var group in day.Groups)
        {
            if (group.Items.Count == 0 && group.AddHref is null) continue;
            any = true;
            if (!string.IsNullOrEmpty(group.Title)) { h.Open(Tag.H3); h.Class("db-group"u8); h.Text(group.Title); h.Close(Tag.H3); }
            if (group.Items.Count > 0) WriteItems(ref h, group, form == Form.Large && group.Numbered);
            if (group.AddHref is { } add) WriteAdd(ref h, day.Date, group, add);
        }
        if (!any) { h.Open(Tag.P); h.Class("db-none"u8); h.T("dayboard.empty"); h.Close(Tag.P); }
        h.Close(Tag.Div);
        h.Close(tag);
    }

    private static void WriteAdd(ref Html h, DateOnly date, BoardGroup group, string href)
    {
        h.Open(Tag.A); h.Class("db-add"u8); if (group.Items.Count == 0) h.Class("db-add-empty"u8); h.Set(Attr.Href, href);
        Icon.Write(ref h, Ic.Plus);
        h.Open(Tag.Span); h.Class("sr-only"u8);
        if (group.AddLabel is { } label) h.Text(label);
        else
        {
            h.T("dayboard.add");
            if (!string.IsNullOrEmpty(group.Title)) { h.Gap(); h.Text(group.Title); }
            SpokenDay(ref h, date);
        }
        h.Close(Tag.Span);
        h.Close(Tag.A);
    }

    private static void WriteItems(ref Html h, BoardGroup group, bool numbered)
    {
        var list = numbered ? Tag.Ol : Tag.Ul;
        h.Open(list); h.Class("list"u8); h.Class("v-rows"u8);     // v-rows: an app's default list look (tiles, dense) does not reach into a day
        var n = 0;
        foreach (var item in group.Items)
        {
            n++;
            IComponent lead;
            if (item.Picture is { } picture)
            {
                if (!Base.Service.RequestChecks.IsOwnImagePath(picture)) throw new ArgumentException("A picture of an entry is a path of this server.", nameof(group));
                lead = new Avatar { Image = picture, Square = true };
            }
            else lead = new Lead(item.Icon, item.Tone);
            if (numbered) lead = new NumberedLead(n, lead);
            IReadOnlyList<IComponent>? extra = null;
            if (item.Part is { Number: > 1 } part) extra = [new PartLine(part)];
            new ListRow(lead, new Text(item.Title), item.Line is null ? null : new Text(item.Line)) { Href = item.Href, Extra = extra }.Write(ref h);
        }
        h.Close(list);
    }

    /// <summary>A day beside the large one, as one row: weekday and number, the titles of the first group with entries in one line and the rest in the next. A link when the day has a page.</summary>
    private static void WriteRow(ref Html h, BoardDay day, bool today)
    {
        var tag = day.Href is null ? Tag.Div : Tag.A;
        h.Open(tag); h.Class("db-row"u8); if (today) h.Class("today"u8); if (day.Href is { } href) h.Set(Attr.Href, href);
        h.Open(Tag.Span); h.Class("db-d"u8);
        h.Open(Tag.Span); h.T(Weekday(day.Date)); h.Close(Tag.Span);
        h.Gap(); h.Open(Tag.B); h.Number(day.Date.Day); h.Close(Tag.B);
        h.Open(Tag.Span); h.Class("sr-only"u8); h.Gap(); h.T(MonthKeys[day.Date.Month - 1]); h.Close(Tag.Span);
        h.Close(Tag.Span);
        h.Open(Tag.Span); h.Class("db-titles"u8);
        if (today) TodayTag(ref h);
        var lines = 0;
        foreach (var group in day.Groups)
        {
            if (group.Items.Count == 0) continue;
            var joined = lines == 2;
            if (!joined) { if (lines == 1) h.Close(Tag.Span); h.Gap(); h.Open(Tag.Span); h.Class("db-line"u8); lines++; }
            foreach (var item in group.Items)
            {
                if (joined) h.Text(" · ");
                h.Text(item.Title);
                joined = true;
            }
        }
        if (lines > 0) h.Close(Tag.Span);
        else { h.Gap(); h.Open(Tag.Span); h.Class("db-none"u8); h.T("dayboard.empty"); h.Close(Tag.Span); }
        h.Close(Tag.Span);
        h.Close(tag);
    }

    /// <summary>The number of an entry before its tile. The list is ordered, so a screen reader has the number already.</summary>
    private sealed class NumberedLead(int number, IComponent lead) : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Span); h.Class("db-n"u8); h.Set(Attr.AriaHidden, "true"); h.Number(number); h.Close(Tag.Span);
            lead.Write(ref h);
        }
    }

    private sealed class PartLine(BoardPart part) : IComponent
    {
        public void Write(ref Html h)
        {
            h.Open(Tag.Span); h.Class("db-part"u8); h.T("dayboard.part", ("n", part.Number), ("m", part.Of)); h.Close(Tag.Span);
        }
    }
}
