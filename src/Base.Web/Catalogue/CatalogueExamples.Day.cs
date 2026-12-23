using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The day bar and the state hero (decision 965). All data is made up.</summary>
internal static partial class CatalogueExamples
{
    [Example("Calendar", "Day bar", "A day or up to seven days as a bar of 24 hours with coloured spans, the hours under it and a legend of the tones in use (DayBar with DayBarRow and DaySpan). Times are minutes after midnight; to before from runs over midnight, the rest is drawn at the start of the next row (one row: of the same bar). Now draws a line in today's row. Every row also says its spans in words for a screen reader.", typeof(DayBar), typeof(DayBarRow), typeof(DaySpan), typeof(DayTone))]
    private static IComponent DayBars()
    {
        // show
        DaySpan care = new(180, 225, DayTone.Info, "Care"), evening = new(1080, 1380, DayTone.Accent, "Evening", "Window");
        DaySpan weekend = new(540, 1380, DayTone.Accent, "Weekend", "Window"), night = new(1320, 120, DayTone.Neutral, "Night copy");
        return new El(Tag.Div,
            new Card("catalog.daybar.day", new DayBar("catalog.daybar.day", [new([care, evening], Today: true)]) { Now = 14 * 60 + 30 }),
            new Card("catalog.daybar.week", new DayBar("catalog.daybar.week", [
                new([care, evening], "Mon"), new([care, evening], "Tue"), new([care, evening], "Wed", Today: true), new([care, evening], "Thu"),
                new([care, evening, night], "Fri"), new([weekend], "Sat"), new([weekend], "Sun")]) { Now = 14 * 60 + 30 }),
            new Card("catalog.daybar.night", new DayBar("catalog.daybar.night", [new([night])])),
            new Card("catalog.daybar.empty", new DayBar("catalog.daybar.empty", [new([], Today: true)]) { Now = 9 * 60 })).Class("stack");
        // an app: new DayBar("days.label", rows) { Now = minute of the day in the zone it shows }
        // end
    }

    [Example("Building blocks", "State hero", "A large card that says one state in words: an icon tile, one sentence (role status), one line of why and, under them, any part, for example a DayBar (StateHero). The tone (accent, ok, warn, danger, neutral) colours only the tile.", typeof(StateHero), typeof(StateTone))]
    private static IComponent StateHeroes()
    {
        // show
        return new El(Tag.Div,
            new StateHero("Asleep since 10:44", "Wakes at 18:00 (end of work)", new DayBar("catalog.daybar.day", [new([new(1080, 1380, DayTone.Accent, "Evening", "Window")], Today: true)]) { Now = 14 * 60 + 30 }) { Symbol = "moon" },
            new StateHero("Backup is overdue", "The last one ran 9 days ago.") { Symbol = "alert", Tone = StateTone.Warn }).Class("stack");
        // an app: new StateHero(state, why, body) { Symbol = "moon", Tone = StateTone.Neutral }, the sentences made from its own state
        // end
    }
}
