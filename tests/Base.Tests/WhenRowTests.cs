using Base.Ui;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Base.Tests;

/// <summary>Day, from and to in one line (<see cref="WhenRow"/>, decision 958): what the server reads, what it writes, and the pure part of its script, run in node.</summary>
public sealed class WhenRowTests
{
    private static string Markup(IComponent c, out IReadOnlyList<string> uses)
    {
        var texts = HtmlWriterTests.Texts(("whenrow.date", "Date"), ("whenrow.from", "From"), ("whenrow.to", "To"), ("whenrow.all_day", "All day"), ("whenrow.several_days", "Several days"), ("whenrow.last_day", "Last day"),
            ("form.error.end_not_after_start", "The end must be after the start."), ("datepicker.prev", "p"), ("datepicker.next", "n"), ("datepicker.clear", "c"), ("datepicker.empty", "e"));
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var collected = new PageUses();
        var h = new Html(buffer, texts, "t", null, collected);
        c.Write(ref h);
        uses = collected.Files;
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void One_line_of_day_from_and_to_with_plain_fields_and_the_error_below_it()
    {
        var state = FormState.Failed(new Dictionary<string, string> { ["date"] = "2026-12-22", ["start"] = "18:00", ["end"] = "17:00" }, new Dictionary<string, string> { ["end"] = "end_not_after_start" }, focus: false);
        var html = Markup(new WhenRow(state), out var uses);
        Assert.Contains("c/WhenRow.js", uses);
        Assert.Contains("name=\"date\" type=\"date\" value=\"2026-12-22\"", html);
        Assert.Contains("name=\"start\" type=\"text\" value=\"18:00\" inputmode=\"numeric\"", html);
        Assert.Contains("name=\"allDay\"", html);
        Assert.Contains("name=\"days\"", html);
        Assert.DoesNotContain("required", html);                                      // a hidden field must never block the send
        Assert.True(html.IndexOf("class=\"field-error\"", StringComparison.Ordinal) > html.IndexOf("name=\"end\"", StringComparison.Ordinal));
        Assert.Contains("<span>To: The end must be after the start.</span>", html);
        // the day stands on the button before any script, short (these texts count as German: a dot after the day)
        Assert.Contains("bd-button", html);
        Assert.Contains(">Tue, 22. Dec", html);          // with the year when the test runs in another one
        Assert.Equal("Tue, 22. Dec", DateRange.ShortDay(HtmlWriterTests.Texts(), new DateOnly(2026, 12, 22), 2026));
        Assert.Equal("Fri, 1. Jan 2027", DateRange.ShortDay(HtmlWriterTests.Texts(), new DateOnly(2027, 1, 1), 2026));
        Assert.DoesNotContain("name=\"days\"", Markup(new WhenRow(FormState.New()) { WithSeveralDays = false, WithAllDay = false }, out _));
    }

    [Theory]
    [InlineData("1830", "18:30")]
    [InlineData("18.30", "18:30")]
    [InlineData("18", "18:00")]
    [InlineData("930", "09:30")]
    [InlineData("24", "24")]
    [InlineData("abc", "abc")]
    public void A_typed_time_is_written_as_hours_and_minutes(string typed, string written) => Assert.Equal(written, WhenRow.Written(typed));

    [Fact]
    public void The_row_is_read_with_one_TryRead()
    {
        var post = new FormData(new FormCollection(new Dictionary<string, StringValues> { ["date"] = "2026-12-22", ["start"] = "1800", ["end"] = "19", ["endDate"] = "2026-12-30" }));
        Assert.True(WhenRow.TryRead(post, out var times, out var wrong));          // the last day counts only with "several days"
        Assert.Empty(wrong);
        Assert.Equal(new WhenTimes(new(2026, 12, 22), new(2026, 12, 22), new(18, 0), new(19, 0), false), times);
    }

    [Theory]
    [InlineData("", "", "18:00", "19:00", false, "date", "required")]
    [InlineData("2026-12-22", "", "18:00", "18:00", false, "end", "end_not_after_start")]
    [InlineData("2026-12-22", "2026-12-21", "18:00", "19:00", false, "endDate", "end_not_after_start")]
    [InlineData("2026-12-22", "", "x", "19:00", false, "start", "invalid")]
    [InlineData("2026-12-22", "", "18:00", "", false, "end", "required")]
    public void A_wrong_value_is_named_at_its_field(string date, string last, string from, string to, bool allDay, string field, string code)
    {
        Assert.False(WhenRow.TryRead(date, last, from, to, allDay, out _, out var wrong));
        Assert.Equal(code, wrong[field]);
    }

    [Fact]
    public void A_whole_day_needs_no_times_and_a_night_ends_on_the_next_day()
    {
        Assert.True(WhenRow.TryRead("2026-12-22", "", "", "", true, out var whole, out _));
        Assert.True(whole.AllDay);
        Assert.True(WhenRow.TryRead("2026-12-22", "2026-12-23", "23:00", "01:00", false, out var night, out _));
        Assert.Equal(new DateOnly(2026, 12, 23), night.LastDay);
    }

    [Fact]
    public async Task The_end_follows_the_start_and_past_midnight_the_last_day_follows()
    {
        var node = new[] { "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(node is null, "node is not installed here");
        var dir = Directory.CreateTempSubdirectory("base-when-");
        try
        {
            File.Copy(Repo.Path_("src", "Base.Ui", "Components", "WhenRow", "WhenRow.js"), Path.Combine(dir.FullName, "WhenRow.mjs"));
            File.Copy(Repo.Path_("tests", "Base.Tests", "js", "when-row.test.mjs"), Path.Combine(dir.FullName, "when-row.test.mjs"));
            var start = new System.Diagnostics.ProcessStartInfo(node!, ["--test", "when-row.test.mjs"]) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dir.FullName };
            using var proc = System.Diagnostics.Process.Start(start)!;
            var output = await proc.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = await proc.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await proc.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(proc.ExitCode == 0, string.Join('\n', output.Split('\n').Where(l => l.Contains("not ok") || l.Contains("expected") || l.Contains("actual")).Take(20)) + error);
        }
        finally { dir.Delete(true); }
    }
}
