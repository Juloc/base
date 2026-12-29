using System.Buffers;
using System.Text;
using Base.Ui;

namespace Base.Tests;

/// <summary>A row menu that fits the row (entries shown by the row's words) and has icons in the row (Table.js reads the marks).</summary>
public class RowMenuTests
{
    private sealed record Mail(Guid Id, bool Seen);

    private static string Render(TableMenu<Mail> menu)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts(("t.a", "A"), ("t.l", "L"), ("t.empty", "-"), ("t.read", "Read"), ("t.unread", "Unread"), ("table.row_menu", "More"), ("table.actions", "Actions"), ("table.resize", "W"), ("table.columns", "C"), ("table.select", "S")), "TOK");
        Column<Mail>[] columns = [new("t.a", static (ref Html h, Mail m) => h.Text("x"))];
        new Table<Mail>([new Mail(Guid.NewGuid(), false)], columns, "t.empty") { LabelKey = "t.l", Explorer = true, RowMenu = menu }.Write(ref h);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void The_row_carries_its_words_and_the_entries_say_which_they_need()
    {
        var html = Render(new TableMenu<Mail>(static m => m.Id,
            MenuItem.Post("t.read", "/x", Ic.Eye).Only("unread").Icon(), MenuItem.Post("t.unread", "/x", Ic.EyeOff).Not("unread")) { Flags = static m => m.Seen ? "" : "unread" });
        Assert.Contains("data-f=\"unread\"", html);
        Assert.Contains("data-if=\"unread\" data-inrow", html);
        Assert.Contains("data-unless=\"unread\"", html);
        Assert.Contains("data-keep=\"300\"", html);
    }

    [Fact]
    public void A_menu_without_them_is_written_as_before()
    {
        var html = Render(new TableMenu<Mail>(static m => m.Id, MenuItem.Post("t.read", "/x", Ic.Eye)));
        Assert.DoesNotContain("data-inrow", html);
        Assert.DoesNotContain("data-keep", html);
        Assert.DoesNotContain("data-f=", html);
    }

    [Fact]
    public void A_row_without_an_id_has_its_key()
    {
        Assert.Contains("data-id=\"42\"", Render(TableMenu<Mail>.ByKey(static _ => "42", MenuItem.Link("t.read", "/x/{id}", Ic.Eye))));
        Assert.Throws<ArgumentException>(() => Render(TableMenu<Mail>.ByKey(static _ => "a/b", MenuItem.Link("t.read", "/x/{id}", Ic.Eye))));
    }
}
