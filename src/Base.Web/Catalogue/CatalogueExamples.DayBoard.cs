using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The examples of <see cref="DayBoard"/> (decision 934). The same rules as in <c>CatalogueExamples.cs</c>: the C# shown is the text between <c>// show</c> and <c>// end</c> of the method. Everything in them is made up.</summary>
internal static partial class CatalogueExamples
{
    [Example("Calendar", "Day board", "The days of a week side by side with their entries. From 900 px one set-in tray per day, as many columns as days (5 or 7); on a phone the days stand under each other and fold without script, today open. A day with an address opens it; a group with an address for a new entry has a plus. Weekday and \"today\" follow the person's language and zone. No script.", typeof(DayBoard), typeof(BoardDay), typeof(BoardGroup), typeof(BoardItem), Wide = true)]
    private static IComponent DayBoardExample()
    {
        // show
        return new DayBoard(DayBoardWeek());
        // end
    }

    [Example("Calendar", "Day board with one day large", "The same days with one day large (Focus): its entries are big and, in a numbered group, numbered. The other days stand beside it: from 1800 px as trays, two side by side, below that as one row each; on a phone under the large day.", typeof(DayBoard), Wide = true)]
    private static IComponent DayBoardFocusExample()
    {
        // show
        return new DayBoard(DayBoardWeek()) { Focus = new DateOnly(2026, 11, 17) };
        // end
    }

    [Example("Calendar", "Day board for the meals of a week", "Seven days with two slots under the period stepper for weeks (the board has no head of its own). A dish can have a small picture and a category tone; an entry over several days says \"day 2 of 3\" and is quieter from the second day; an empty slot is a quiet plus. On a phone the days that are over are one low row and today is open.", typeof(DayBoard), typeof(BoardPart), typeof(PeriodStepper), Wide = true)]
    private static IComponent DayBoardMealsExample()
    {
        // show
        BoardGroup Slot(string title, params BoardItem[] dishes) => new(title, dishes) { AddHref = "/base/catalog?add=" + title };
        BoardItem Dish(string title, string line, string tone = "cat-2") => new("book", tone, title, line, "/base/catalog");
        BoardDay Day(int date, params BoardGroup[] slots) => new(new DateOnly(2026, 11, date), slots) { Href = "/base/catalog?day=" + date, Today = date == 18 };
        BoardItem Stew(int part) => Dish("Pumpkin stew", "40 minutes", "cat-6") with { Part = new BoardPart(part, 3) };
        return new El(Tag.Div,
            new PeriodStepper("/base/catalog", Period.Of(PeriodKind.Week, new DateOnly(2026, 11, 18))) { Kinds = [PeriodKind.Week] },
            new DayBoard([
                Day(16, Slot("Lunch", Stew(1)), Slot("Dinner", Dish("Bread and cheese", "10 minutes"))),
                Day(17, Slot("Lunch", Stew(2)), Slot("Dinner", Dish("Lentil salad", "25 minutes", "cat-4"))),
                Day(18, Slot("Lunch", Stew(3)), Slot("Dinner", Dish("Rice with vegetables", "30 minutes") with { Picture = "/base/catalog/sample/receipt-1.svg" })),
                Day(19, Slot("Lunch"), Slot("Dinner", Dish("Potato soup", "35 minutes", "cat-5"))),
                Day(20, Slot("Lunch", Dish("Pasta with tomatoes", "20 minutes", "cat-1")), Slot("Dinner")),
                Day(21, Slot("Lunch"), Slot("Dinner", Dish("Vegetable pizza from the oven", "1 hour", "cat-0"))),
                Day(22, Slot("Lunch"), Slot("Dinner"))])).Class("stack");
        // end
    }

    private static IReadOnlyList<BoardDay> DayBoardWeek()
    {
        BoardItem Song(string title) => new("volume", "cat-3", title, "Song", "/base/catalog");
        BoardItem Craft(string title) => new("spark", "cat-6", title, "Activity · 20 minutes", "/base/catalog");
        BoardDay Day(int date, BoardItem[] circle, BoardItem[] crafts) => new(new DateOnly(2026, 11, date),
            [new BoardGroup("Morning circle", circle) { Numbered = true, AddHref = "/base/catalog?add=" + date }, new BoardGroup("Activities", crafts)]) { Href = "/base/catalog?day=" + date, Today = date == 17 };
        return
        [
            Day(16, [Song("Hello, little sunbeams"), Song("Ten fingers wake up")], [Craft("Autumn feeling bags")]),
            Day(17, [Song("Hello, little sunbeams"), Song("The hedgehog and the leaves"), Song("The autumn wind song")], [Craft("Count and sort chestnuts")]),
            Day(18, [Song("Hello, little sunbeams")], [Craft("Falling leaves dance"), Craft("Walk to the pile of leaves")]),
            Day(19, [Song("The autumn wind song")], [Craft("Hedgehogs from clay")]),
            new BoardDay(new DateOnly(2026, 11, 20), []) { Href = "/base/catalog?day=20", Today = false },
        ];
    }
}
