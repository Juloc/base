using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The examples of the parts of a task page (decision 935): the date tile, the choice with pictures, the written-open calendar and time, the day and group columns and the tick cell's lead, meter and tag. Same rules as <c>CatalogueExamples.cs</c>.</summary>
internal static partial class CatalogueExamples
{
    [Example("Building blocks", "Date tile", "A day as a small inset tile, the lead of a row: weekday, day, month. Today or late is red, the next two days are amber (SoonDays); a reader hears the whole date and the word. Quiet takes the tone away (done).", typeof(DateTile))]
    private static IComponent DateTileExample()
    {
        // show
        var today = new DateOnly(2027, 1, 15);
        return new Card(null, new RowList(
            new ListRow(new DateTile(today.AddDays(-1), today), new Text("Print the observation sheet"), new Text("BHF, homework")),
            new ListRow(new DateTile(today, today), new Text("Read the text on attachment"), new Text("EBG, homework")),
            new ListRow(new DateTile(today.AddDays(2), today), new Text("Pick a song with movements"), new Text("BEF II, homework")),
            new ListRow(new DateTile(today.AddDays(13), today), new Text("Practice report, part 2"), new Text("Elaboration")),
            new ListRow(new DateTile(today, today) { Quiet = true }, new Text("Worksheet on prejudices"), new Text("Done")))) { Flush = true };
        // end
    }

    [Example("Forms", "Choice with pictures", "A radio group of small pictures with a name, up to about a dozen (a subject, a notebook). Wide they wrap, on a phone they swipe and the chosen one is in view. Real radios; without script they are plain radios. A picture is a path of this server.", typeof(PictureChoice), typeof(PictureOption))]
    private static IComponent PictureChoiceExample()
    {
        // show
        return new PictureChoice("fach", "catalog.task.subject", FormState.Empty, Subjects(), "UVL");
        // end
    }

    private static PictureOption[] Subjects() =>
        [.. new[] { "BHF", "BEF I", "BEF II", "EBG", "UVL", "Deutsch", "Praxis" }.Select((name, i) => new PictureOption(name, name, CatalogueSamplePages.Path("cover-" + (i + 1))))];

    [Example("Forms", "Calendar written open", "A date field with its month open under it: days the app names (a timetable, following the chosen subject: MarksFollow) stand on a soft ground and a line says what that means, days before the minimum are off, a time stands beside the field with \"Other time\" for a free minute. Without script the native date field stays.", typeof(FormControl), typeof(TimePick), typeof(MarkSet))]
    private static IComponent OpenCalendarExample()
    {
        // show
        var state = FormState.Empty;
        DateOnly[] Days(params int[] days) => [.. days.Select(d => new DateOnly(2027, 1, d))];
        var until = new FormControl("until", "catalog.choicesdialog.due", state, ControlKind.Date, start: "2027-01-20")
            .Range("2027-01-11", null)
            .OpenCalendar(beside: new TimePick("at", "catalog.task.time", state, [new(7, 50), new(9, 40), new(11, 20), new(13, 50)], "09:40"))
            .MarksFollow("lesson", "catalog.task.lessons",
                new("UVL", "UVL", Days(13, 20, 27)), new("BHF", "BHF", Days(15, 22, 29)), new("EBG", "EBG", Days(14, 15, 21, 22, 28, 29)));
        Choice[] lessons = [new("UVL", "", Text: "UVL"), new("BHF", "", Text: "BHF"), new("EBG", "", Text: "EBG")];
        return new Form("/base/catalog", new FormSelect("lesson", "catalog.task.subject", state, lessons, "UVL"), until, Button.Primary("common.save", Ic.Check));
        // end
    }

    [Example("Lists", "Day columns", "A row of days of equal width and height on the inset ground, with the app's own cards: today has the accent line and says so, past days are quieter, days without entries quiet, a note in the head (Practice). Narrow (a phone) they stand below each other and the empty ones are left out.", typeof(DayColumns), typeof(DayColumn))]
    private static IComponent DayColumnsExample()
    {
        // show
        var today = new DateOnly(2027, 1, 14);
        var monday = new DateOnly(2027, 1, 11);
        return new DayColumns(
        [
            new(monday, [], "Practice"),
            new(monday.AddDays(1), [TaskCard("Print the observation sheet", "BHF")], "Practice"),
            new(monday.AddDays(2), [TaskCard("Read the text on attachment", "EBG")]),
            new(today, [TaskCard("Pick a song with movements", "BEF II"), TaskCard("Worksheet on prejudices", "UVL")]),
            new(monday.AddDays(4), []),
        ], today);
        // end
    }

    [Example("Lists", "Group columns", "Columns for any groups (subjects): as many as fit the width, each with a head of picture, name and count and the app's own cards. An empty group is quiet and left out on a phone.", typeof(GroupColumns), typeof(ColumnGroup))]
    private static IComponent GroupColumnsExample()
    {
        // show
        return new GroupColumns(
        [
            new("BHF", [TaskCard("Print the observation sheet", "Homework")]) { Picture = CatalogueSamplePages.Path("cover-1"), Count = "1 open" },
            new("BEF II", [TaskCard("Pick a song with movements", "Homework"), TaskCard("Offer with a sound story", "Elaboration")]) { Picture = CatalogueSamplePages.Path("cover-3"), Count = "2 open" },
            new("Deutsch", [TaskCard("Class test German 2", "Study")]) { Picture = CatalogueSamplePages.Path("cover-6"), Count = "1 open" },
            new("Praxis", []) { Picture = CatalogueSamplePages.Path("cover-7"), Count = "nothing open" },
        ]);
        // end
    }

    [Example("Building blocks", "Task row with date, progress and tag", "The tick cell's options: a date tile as the lead, a picture, a bar of the steps inside the text column and a tag beside the title that moves under the title (never under the ring) where the column is narrow.", typeof(TickCell), typeof(Meter), typeof(DateTile))]
    private static IComponent TickCellPartsExample()
    {
        // show
        var today = new DateOnly(2027, 1, 15);
        TickCell Row(string title, DateOnly due, string line, Badge badge) => new(title, "/base/catalog", "/base/catalog", "catalog.p7a.tick.named")
        {
            Lead = new DateTile(due, today), Meta = [new(line)], Tag = badge,
        };
        var exam = new TickCell("Class test German 2", "/base/catalog", "/base/catalog", "catalog.p7a.tick.named")
        {
            Lead = new DateTile(today.AddDays(3), today), Meta = [new("Deutsch"), new("2 of 5 steps")],
            Meter = new Meter(2, 5) { Bare = true, LabelText = "2 of 5 steps" }, Tag = Badge.OfText("in 3 days", BadgeKind.Info),
        };
        return new Card(null, new RowList(
            new El(Tag.Li, Row("Read the text on attachment, then answer three questions about it", today, "EBG, homework", Badge.OfText("today", BadgeKind.Danger))),
            new El(Tag.Li, exam),
            new El(Tag.Li, Row("Practice report, part 2", today.AddDays(28), "Elaboration", Badge.OfText("in 4 weeks", BadgeKind.Neutral))))) { Flush = true };
        // end
    }

    private static Card TaskCard(string title, string line) =>
        new(null, new TickCell(title, "/base/catalog", "/base/catalog", "catalog.p7a.tick.named") { Meta = [new(line)] });
}
