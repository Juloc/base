using System.Buffers;
using System.Text;
using Base.Ui;
using Base.Web;
using Base.Web.Catalogue;

namespace Base.Tests;

/// <summary>The week of PeriodStepper (PeriodKind.Week, decision 934).</summary>
public class PeriodWeekTests
{
    private static readonly IReadOnlyDictionary<string, TextSet> Real = Texts.Load(["de", "en", "id"], typeof(Page).Assembly, typeof(Catalogue).Assembly);

    private static string Stepper(PeriodStepper stepper, string language = "de", DateTimeOffset? now = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, Real[language], "tok", null, null, new FormatContext(TimeZoneInfo.Utc, now ?? new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero)));
        stepper.Write(ref h);
        return System.Net.WebUtility.HtmlDecode(Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    private static PeriodStepper Weeks(DateOnly day, int days = 7) => new("/plan", Period.Of(PeriodKind.Week, day)) { Kinds = [PeriodKind.Week], WeekDays = days };

    [Theory]
    [InlineData("2026-12-23", 0, "2026-12-21", "2026-12-27")]
    [InlineData("2026-12-27", 1, "2026-12-28", "2027-01-03")]      // forward over New Year: week 53 of 2026
    [InlineData("2027-01-01", 0, "2026-12-28", "2027-01-03")]      // New Year's day is in a week that began in December
    [InlineData("2027-01-04", -1, "2026-12-28", "2027-01-03")]     // back over New Year
    [InlineData("2025-12-31", 0, "2025-12-29", "2026-01-04")]      // week 1 of 2026 begins in December
    [InlineData("2026-03-29", 0, "2026-03-23", "2026-03-29")]      // the night the clocks change
    public void A_week_is_Monday_to_Sunday(string day, int step, string from, string to)
    {
        var week = Period.Of(PeriodKind.Week, DateOnly.Parse(day), step);
        Assert.Equal((DateOnly.Parse(from), DateOnly.Parse(to)), (week.From, week.To));
    }

    [Theory]
    [InlineData("de", 7, "KW 52 · 21.12. – 27.12.", "KW 53 · 28.12. – 3.1.")]
    [InlineData("de", 5, "KW 52 · 21.12. – 25.12.", "KW 53 · 28.12. – 1.1.")]
    [InlineData("en", 7, "Week 52 · 21 Dec – 27 Dec", "Week 53 · 28 Dec – 3 Jan")]
    [InlineData("id", 5, "Mg 52 · 21 Des – 25 Des", "Mg 53 · 28 Des – 1 Jan")]
    public void The_week_is_named_with_its_number_and_days(string language, int days, string week52, string week53)
    {
        Assert.Contains($"<span class=\"period-long\">{week52}</span>", Stepper(Weeks(new(2026, 12, 23), days), language));
        Assert.Contains($"<span class=\"period-long\">{week53}</span>", Stepper(Weeks(new(2027, 1, 2), days), language));
    }

    [Fact]
    public void A_week_of_another_year_says_the_year_and_the_address_is_like_the_others()
    {
        var html = Stepper(Weeks(new(2027, 1, 4)));
        Assert.Contains("KW 1/2027 · 4.1. – 10.1.", html);
        Assert.Contains("href=\"/plan?kind=week&day=2026-12-28\"", html);
        Assert.Contains("href=\"/plan?kind=week&day=2027-01-11\"", html);
    }

    [Theory]
    [InlineData("de", "Diese Woche")]
    [InlineData("en", "This week")]
    [InlineData("id", "Minggu ini")]
    public void This_week_is_offered_only_from_another_week(string language, string words)
    {
        Assert.DoesNotContain("period-now", Stepper(Weeks(new(2026, 12, 21)), language));
        var other = Stepper(Weeks(new(2026, 12, 14)), language);
        Assert.Contains($"href=\"/plan?kind=week&day=2026-12-21\">{words}</a>", other);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("week", "nonsense")]
    [InlineData("nonsense", "2026-12-23x")]
    [InlineData("week", "9999-12-31")]
    public void A_bad_value_in_the_address_is_this_week(string? kind, string? day)
    {
        var week = Period.FromQuery(kind, day, new DateOnly(2026, 12, 23), PeriodKind.Week, kinds: [PeriodKind.Week]);
        Assert.Equal((PeriodKind.Week, new DateOnly(2026, 12, 21)), (week.Kind, week.From));
    }

    [Fact]
    public void A_page_that_does_not_name_the_week_is_not_handed_one()
    {
        Assert.Equal(PeriodKind.Month, Period.FromQuery("week", "2026-12-23", new DateOnly(2026, 12, 23)).Kind);
        var buffer = Stepper(new PeriodStepper("/p", Period.Of(PeriodKind.Month, new DateOnly(2026, 12, 23))));
        Assert.DoesNotContain("kind=week", buffer);
        Assert.DoesNotContain("period-now", buffer);
    }
}
