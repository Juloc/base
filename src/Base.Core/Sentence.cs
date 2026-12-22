namespace Base.Core;

/// <summary>What a find of a sentence is. A range "14-15 Uhr" is one <see cref="Time"/> find; <see cref="Length"/> is a length or size in minutes.</summary>
public enum SentenceKind { Day, Time, Repeat, Length, Priority, AllDay, Place, List }

/// <summary>The unit of a repeat.</summary>
public enum SentenceUnit { Day, Week, Month, Year }

/// <summary>
/// How a sentence says something comes back, neutral: every <see cref="Every"/> <see cref="Unit"/>s; <see cref="Weekdays"/> are the named weekdays as bits (Monday = 1, Sunday = 64; 0: none named)
/// and <see cref="DayOfMonth"/> the named day of a month. Each app turns it into its own rule.
/// </summary>
public sealed record SentenceRepeat(SentenceUnit Unit, int Every, int Weekdays = 0, int? DayOfMonth = null);

/// <summary>One entry a sentence may name: its name (several words are matched as a whole) and further names it is known by.</summary>
public sealed record SentenceEntry(Guid Id, string Name)
{
    public IReadOnlyList<string> Also { get; init; } = [];
}

/// <summary>
/// A list of names a sentence may name. <see cref="Key"/> tells the app which list a pick is from; two lists of one key share "the first only counts" (an old mark beside a new one).
/// With a <see cref="Mark"/> an entry is found as <c>#name</c>; with <see cref="Bare"/> (or no mark at all) also by the words alone, as whole words. The longest name wins. Lists are read in their order.
/// </summary>
public sealed record SentenceList(string Key, IReadOnlyList<SentenceEntry> Entries)
{
    public char? Mark { get; init; }
    public bool Bare { get; init; }

    /// <summary>Several entries of this key may be named (labels); otherwise the first counts.</summary>
    public bool Many { get; init; }
}

/// <summary>
/// What a <see cref="SentenceReader"/> reads and how: every kind has a switch (a kind that is off stays in the title) and the few points in which apps differ are options.
/// The defaults read every kind but a place, never fill in what the sentence does not say, and take a weekday name as the NEXT such day, never today.
/// </summary>
public sealed record SentenceRules
{
    public bool Day { get; init; } = true;
    public bool Time { get; init; } = true;

    /// <summary>From-to times ("14-15 Uhr", "from 9 to 10"); needs <see cref="Time"/>.</summary>
    public bool Range { get; init; } = true;

    public bool Repeat { get; init; } = true;

    /// <summary>Yearly repeats ("jährlich", "every year"); needs <see cref="Repeat"/>. Off for an app that has no yearly rule.</summary>
    public bool Yearly { get; init; } = true;

    /// <summary>A length or size ("30min", "2 Stunden").</summary>
    public bool Length { get; init; } = true;

    public bool Priority { get; init; } = true;
    public bool AllDay { get; init; } = true;

    /// <summary>A place after "Ort:" or "in:".</summary>
    public bool Place { get; init; }

    /// <summary>A weekday name on that very weekday means today ("next friday" / "nächsten Freitag" never does).</summary>
    public bool TodayCounts { get; init; }

    /// <summary>A time without a day and without a repeat gives today as the day.</summary>
    public bool TimeMeansToday { get; init; }

    /// <summary>A bare hour after one of the <see cref="TimeLeads"/> is a time ("um 9"), when nothing else in the sentence says one. Off: "um 3 am Bahnhof" stays a title.</summary>
    public bool BareHour { get; init; }

    /// <summary>"24.12" without the last dot is a date, unless a unit follows or a time lead stands before it. Off: "Kapitel 3.4", "Version 2.10".</summary>
    public bool DateWithoutLastDot { get; init; }

    /// <summary>A length counts only beside a day, a time or a repeat ("Plan 1.5 hours of reading" stays a title).</summary>
    public bool LengthNeedsWhen { get; init; }

    /// <summary>The longest length in minutes; more stays in the title.</summary>
    public int MaxMinutes { get; init; } = 600;

    /// <summary>Only this many characters of a text are read; the rest is cut off.</summary>
    public int MaxText { get; init; } = 300;

    /// <summary>Words right before a day that go with it ("am Montag"; an app may add "bis", "on", "zum").</summary>
    public IReadOnlyList<string> DayLeads { get; init; } = ["am"];

    /// <summary>Words right before a time or a range that go with it (an app may add "@", "ab", "von", "from").</summary>
    public IReadOnlyList<string> TimeLeads { get; init; } = ["um", "at"];

    /// <summary>Words right before a length that go with it ("für", "for"); none by default.</summary>
    public IReadOnlyList<string> LengthLeads { get; init; } = [];

    public IReadOnlyList<SentenceList> Lists { get; init; } = [];
}

/// <summary>An entry the sentence named.</summary>
public sealed record SentencePick(string List, Guid Id, string Name);

/// <summary>Where a find stands in the text: <see cref="From"/> and <see cref="Length"/> are character positions; <see cref="List"/> is the list's key for <see cref="SentenceKind.List"/>.</summary>
public sealed record SentenceFind(SentenceKind Kind, int From, int Length, string? List = null);

/// <summary>What a sentence says: the title that is left, what it names (null or false: not named) and where each find stands. Nothing is filled in (<see cref="SentenceRules.TimeMeansToday"/> aside).</summary>
public sealed record Sentence(string Title, DateOnly? Day, TimeOnly? Start, TimeOnly? End, int? Minutes, bool AllDay, SentenceRepeat? Repeat, int? Priority, string? Place,
    IReadOnlyList<SentencePick> Picks, IReadOnlyList<SentenceFind> Finds)
{
    /// <summary>True when nothing but a title was found.</summary>
    public bool OnlyTitle => Finds.Count == 0;

    /// <summary>The first entry named of a list, or null.</summary>
    public SentencePick? Pick(string list) => Picks.FirstOrDefault(p => p.List == list);
}
