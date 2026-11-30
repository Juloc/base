using Base.Ui;

namespace Base.Tests;

/// <summary>The proof that rows are streamed: a table of 200 rows allocates what a table of 2 rows does.</summary>
public class RenderAllocationTests
{
    private sealed record Row(int Id, string Name, DateTimeOffset At);

    private static readonly Column<Row>[] Columns =
    [
        new("c.id", static (ref Html h, Row r) => h.Number(r.Id)),
        new("c.name", static (ref Html h, Row r) => h.Text(r.Name)),
        new("c.at", static (ref Html h, Row r) => h.Moment(r.At)),
    ];

    private static long Allocated(Table<Row> table, TextSet texts, out int bytes)
    {
        using var buffer = new PooledBuffer(512 * 1024); // rented before the measurement: the buffer is the pool's, not the render's
        var before = GC.GetAllocatedBytesForCurrentThread();
        var h = new Html(buffer, texts);
        table.Write(ref h);
        var after = GC.GetAllocatedBytesForCurrentThread();
        bytes = buffer.WrittenCount;
        return after - before;
    }

    [Fact]
    public void A_table_of_200_rows_allocates_no_more_than_a_table_of_2_rows()
    {
        var texts = HtmlWriterTests.Texts(("c.id", "Id"), ("c.name", "Name"), ("c.at", "At"), ("empty", "Nothing"));
        var now = DateTimeOffset.UnixEpoch.AddYears(50);
        var rows = Enumerable.Range(1, 200).Select(i => new Row(i, "Item <" + i + "> & more", now.AddMinutes(i))).ToList();
        var small = new Table<Row>(rows.Take(2).ToList(), Columns, "empty");
        var large = new Table<Row>(rows, Columns, "empty");

        for (var i = 0; i < 5; i++) { Allocated(small, texts, out _); Allocated(large, texts, out _); } // warm up: JIT, caches
        var a2 = Allocated(small, texts, out var bytes2);
        var a200 = Allocated(large, texts, out var bytes200);

        TestContext.Current.SendDiagnosticMessage($"allocated: 2 rows {a2} bytes, 200 rows {a200} bytes (HTML {bytes2} and {bytes200} bytes)");
        Assert.True(bytes200 > 50 * bytes2 / 2, "the 200 rows were really written");
        Assert.True(a200 <= a2 + 128, $"2 rows allocated {a2} bytes, 200 rows {a200} bytes: rows are not streamed");
    }

    [Fact]
    public void No_rows_is_an_empty_state_and_no_table()
    {
        var texts = HtmlWriterTests.Texts(("empty", "Nothing here"));
        var html = HtmlWriterTests.Render((ref Html h) => new Table<Row>([], Columns, "empty").Write(ref h), texts);
        Assert.Contains("Nothing here", html);
        Assert.DoesNotContain("<table", html);
    }
}
