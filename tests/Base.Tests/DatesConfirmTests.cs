using System.Buffers;
using System.Text;
using Base.Core;
using Base.Service;
using Base.Ui;
using Base.Web.Catalogue;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Base.Tests;

/// <summary>The full date (decisions 691), the typed values of a Confirm question (692) and the problem a Confirm shows after PageResult.Again (693).</summary>
public class DatesConfirmTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(typeof(Page).Assembly, typeof(Catalogue).Assembly);
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly DateOnly Today = new(2026, 12, 13);                     // a Sunday
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private static string Run(Func<Span<char>, int> f) { Span<char> b = stackalloc char[Format.BufferSize]; return new string(b[..f(b)]); }

    private static string Render(string language, IComponent c, FormState? posted = null, FormatContext? ctx = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real[language], "tok", null, null, ctx ?? new FormatContext(TimeZoneInfo.Utc, Now), posted);
        c.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private sealed class Date(DateOnly day) : IComponent
    {
        public void Write(ref Html h) => DayLabel.WriteDate(ref h, day, Today);
    }

    [Fact]
    public void The_full_date_is_there_for_today_and_has_the_year_only_when_it_is_not_this_year()
    {
        foreach (var (lang, today, thisYear, other) in new[] { ("en", "Sun 13 Dec", "Wed 2 Dec", "Tue 2 Dec 2025"), ("de", "So., 13. Dez.", "Mi., 2. Dez.", "Di., 2. Dez. 2025") })
        {
            var spec = Real[lang].Format;
            Assert.Equal(today, Run(b => Format.FullDate(b, Today, Today, spec)));
            Assert.Equal(thisYear, Run(b => Format.FullDate(b, new DateOnly(2026, 12, 2), Today, spec)));
            Assert.Equal(other, Run(b => Format.FullDate(b, new DateOnly(2025, 12, 2), Today, spec)));
            Assert.Equal(today, Render(lang, new Date(Today)));                         // DayLabel.Write says "Today" here; WriteDate never does
            Assert.Equal(other, Render(lang, new Date(new DateOnly(2025, 12, 2))));
        }
    }

    private static Confirm Question() => new("catalog.confirm.dates_title", "catalog.confirm.dates_question", null, null, "catalog.confirm.dates", "/x", "/y")
    {
        QuestionShown = [("day", new DateOnly(2026, 12, 2)), ("when", new DateTimeOffset(2026, 11, 30, 13, 5, 0, TimeSpan.Zero)), ("amount", 1234.5m)],
    };

    [Fact]
    public void Typed_values_of_a_question_are_written_in_the_language_and_the_zone_of_the_reader()
    {
        var en = Render("en", Question());
        Assert.Contains("Cancel the booking of Wed 2 Dec (2026-11-30 13:05)? 1,234.5 EUR is paid back.", en);
        var de = Render("de", Question(), ctx: new FormatContext(Berlin, Now));
        Assert.Contains("Buchung vom Mi., 2. Dez. (30.11.2026 14:05) stornieren? 1.234,5 EUR werden zurückgezahlt.", de);
        // an amount keeps its own decimals, a whole number has none
        Assert.Contains("12,50 EUR", Render("de", new Confirm("catalog.confirm.dates_title", "catalog.confirm.dates_question", null, null, "catalog.confirm.dates", "/x", "/y") { QuestionShown = [("day", new DateOnly(2026, 1, 1)), ("when", Now), ("amount", 12.50m)] }));
        Assert.Contains("7 EUR", Render("en", new Confirm("catalog.confirm.dates_title", "catalog.confirm.dates_question", null, null, "catalog.confirm.dates", "/x", "/y") { QuestionShown = [("day", new DateOnly(2026, 1, 1)), ("when", Now), ("amount", 7L)] }));
    }

    [Fact]
    public void A_confirm_after_Again_without_a_field_shows_the_words_of_the_error_and_keeps_its_hidden_fields()
    {
        var entered = new FormData(new Microsoft.AspNetCore.Http.FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { [FormState.FormField] = "confirm-form", ["id"] = "7" }));
        var state = new FormState(entered, null, Error.Conflict("failed", "English for the log"));
        var confirm = new Confirm("catalog.confirm.title", "catalog.confirm.question", "name", "X", "catalog.confirm.off", "/x", "/y") { Fields = [("id", "7")] };
        var html = Render("en", confirm, state);
        Assert.Equal(1, html.Split("role=\"alert\"").Length - 1);
        Assert.Contains("Something went wrong.", html);
        Assert.Contains("name=\"id\" value=\"7\"", html);
        Assert.True(html.IndexOf("role=\"alert\"", StringComparison.Ordinal) < html.IndexOf("<form", StringComparison.Ordinal));
        Assert.DoesNotContain("role=\"alert\"", Render("en", confirm, FormState.Empty));
        Assert.DoesNotContain("role=\"alert\"", Render("en", confirm));
    }

    [Page("/probe-confirm", Permissions.Session)]
    public sealed class ConfirmProbePage : Page
    {
        public override ValueTask Load(PageContext c) => ValueTask.CompletedTask;
        public override ValueTask<PageResult> Post(PageContext c, FormData form) => ValueTask.FromResult(PageResult.Again(Error.Conflict("failed", "English for the log")));
        public override void Define(PageBody page) => page.Add(new Confirm("catalog.confirm.title", "catalog.confirm.question", "name", "X", "catalog.confirm.off", "/probe-confirm", "/") { Fields = [("id", "7")] });
    }

    [Fact]
    public async Task A_posted_confirm_answered_with_Again_shows_the_problem_and_posts_its_fields_again()
    {
        await using var db = await TestDb.CreateAsync(migrate: false);
        await using var kit = await StartAppKit.StartAsync(db, map: app => app.MapPages(t => t == typeof(ConfirmProbePage), typeof(DatesConfirmTests).Assembly));
        var member = await kit.AddPersonAsync("Test Person", "member", "en");
        var posted = await kit.SendFormAsync("/probe-confirm", member, (FormState.FormField, "confirm-form"), ("id", "7"));
        Assert.Contains("role=\"alert\"", posted.Html);
        Assert.Contains("Something went wrong.", posted.Html);
        Assert.Contains("name=\"id\" value=\"7\"", posted.Html);
    }
}
