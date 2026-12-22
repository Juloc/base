using Base.Core;

namespace Base.Tests.SentencesTodo;

// What To-Do writes around the base's SentenceReader: its lists, its options and its shape of the result. The tests beside it are To-Do's own, unchanged.

public sealed record CaptureArea(Guid Id, string Name, bool Household);

public sealed record CaptureLabel(Guid Id, string Name);

public sealed record CapturePerson(Guid Id, string Name);

public sealed record CaptureRepeat(string Comes, int N, string Unit, int Days);

public sealed record Captured(string Title, Guid? AreaId, Guid? PersonId, DateOnly? Day, TimeOnly? Time = null, CaptureRepeat? Repeat = null, Guid[]? LabelIds = null, int? Priority = null, int? Minutes = null);

public static class Capture
{
    public static Captured Parse(string? text, DateOnly today, IReadOnlyList<CaptureArea> areas, IReadOnlyList<CapturePerson> people, IReadOnlyList<CaptureLabel>? labels = null)
    {
        var persons = people.Select(p => new SentenceEntry(p.Id, p.Name)).ToList();
        SentenceRules Rules(bool household) => new()
        {
            TimeMeansToday = true, Range = false, AllDay = false, Yearly = false, MaxText = 400,
            Lists =
            [
                new("person", persons) { Mark = '+' },
                new("label", [.. (labels ?? []).Select(l => new SentenceEntry(l.Id, l.Name))]) { Mark = '@', Many = true },
                new("person", persons) { Mark = '@' },          // the old way, where no label of that name exists
                new("area", [.. areas.Where(a => !household || a.Household).Select(a => new SentenceEntry(a.Id, a.Name))]) { Mark = '#' },
            ],
        };
        var got = SentenceReader.Read(text, today, Rules(false));
        if (got.Pick("person") is not null) got = SentenceReader.Read(text, today, Rules(true));          // a person makes it the household's: only its areas count
        var ids = got.Picks.Where(p => p.List == "label").Select(p => p.Id).ToArray();
        var repeat = got.Repeat is { } r ? new CaptureRepeat(r.Weekdays != 0 ? "weekdays" : "every", r.Every, r.Unit.ToString().ToLowerInvariant(), r.Weekdays) : null;
        return new(got.Title, got.Pick("area")?.Id, got.Pick("person")?.Id, got.Day, got.Start, repeat, ids.Length == 0 ? null : ids, got.Priority, got.Minutes);
    }
}
