using Base.Ui;

namespace Base.Tests;

/// <summary>The three keys under the list of the desk's panel (decision 1048): without the option the markup is as before, with it the head goes, the bar stands after the list and its keys follow what there is.</summary>
public class NoticeKeysTests
{
    private static readonly string[] Keys = ["notif.title", "notif.read_all_short", "notif.clear", "notif.open", "notif.none", "notif.none_text", "notif.unread", "notif.mark_read", "notif.dismiss", "notif.loading", "notif.summary"];
    private static NoticeEntry Entry(bool read) => new(1, "Todo", "Title", "Body", null, "info", new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero), read);

    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts([.. Keys.Select(k => (k, k))]));

    private static string List(bool keys, params NoticeEntry[] entries) => Render(new NoticeList(entries, "/notifications") { Keys = keys });

    [Fact]
    public void A_card_and_a_toast_show_the_picture_of_the_app_only_from_this_server_and_no_bell()
    {
        var own = Entry(false) with { Picture = "/desk/icons/todo.png" };
        var html = List(true, own);
        Assert.Contains("class=\"notice-pic\" src=\"/desk/icons/todo.png\" alt=\"\"", html);
        Assert.DoesNotContain("notice-new", html);
        var toast = Render(new NoticeToast(own));
        Assert.Contains("notice-pic", toast);
        Assert.Contains("Todo", toast);
        Assert.DoesNotContain("toast-sign", toast);
        foreach (var bad in new[] { "https://other.example/x.png", "//other.example/x.png" })
            Assert.DoesNotContain("<img", List(true, own with { Picture = bad }));
        Assert.Contains("toast-sign", Render(new NoticeToast(Entry(false))));
    }

    // the button of one of the two posting keys, from its "do" field on
    private static string Button(string html, string what)
    {
        var from = html.IndexOf("value=\"" + what + "\"", html.IndexOf("notice-keys", StringComparison.Ordinal), StringComparison.Ordinal);
        var open = html.IndexOf("<button", from, StringComparison.Ordinal);
        return html[open..html.IndexOf('>', open)];
    }

    [Fact]
    public void Without_the_keys_the_list_is_as_before_and_with_them_the_same_list_without_its_head()
    {
        var entries = new[] { Entry(false), Entry(true) with { Id = 2 } };
        var without = List(false, entries);
        var with = List(true, entries);
        Assert.Equal(Render(new NoticeList(entries, "/notifications")), without);
        Assert.Contains("notice-bulk", without);
        Assert.DoesNotContain("notice-keys", without);
        Assert.DoesNotContain("stack-key", without);
        var list = without[without.IndexOf("<div class=\"notice-list\">", StringComparison.Ordinal)..];
        Assert.StartsWith(list, with);
        Assert.StartsWith("<div class=\"notice-keys\">", with[list.Length..]);
        Assert.DoesNotContain("notice-bulk", with);
    }

    [Fact]
    public void The_keys_are_three_in_their_order_and_off_when_there_is_nothing_to_do()
    {
        var unread = List(true, Entry(false));
        var bar = unread[unread.IndexOf("notice-keys", StringComparison.Ordinal)..];
        Assert.True(bar.IndexOf("notif.read_all_short", StringComparison.Ordinal) < bar.IndexOf("notif.clear", StringComparison.Ordinal));
        Assert.True(bar.IndexOf("notif.clear", StringComparison.Ordinal) < bar.IndexOf("notif.open", StringComparison.Ordinal));
        Assert.Contains("href=\"/notifications\"", bar);
        Assert.Contains("danger-ink", Button(unread, "clear"));
        Assert.DoesNotContain("disabled", Button(unread, "all"));
        Assert.DoesNotContain("disabled", Button(unread, "clear"));

        var read = List(true, Entry(true));
        Assert.Contains("disabled", Button(read, "all"));
        Assert.DoesNotContain("disabled", Button(read, "clear"));

        var none = List(true);
        Assert.Contains("disabled", Button(none, "all"));
        Assert.Contains("disabled", Button(none, "clear"));
        Assert.Contains("href=\"/notifications\"", none[none.IndexOf("notice-keys", StringComparison.Ordinal)..]);
    }

    [Fact]
    public void The_line_of_the_desk_asks_for_the_form_with_the_keys_only_when_the_option_is_on()
    {
        var off = Render(new Inline((ref Html h) => DeskPanel.Write(ref h, 2)));
        Assert.Contains("data-src=\"/notifications/panel\"", off);
        Assert.Contains("search-open", off);
        Assert.DoesNotContain("notice-keys", off);
        var on = Render(new Inline((ref Html h) => DeskPanel.Write(ref h, 2, true)));
        Assert.Contains("data-src=\"/notifications/panel?keys=1\"", on);
        Assert.Contains("notice-keys", on);
        Assert.DoesNotContain("search-open", on);
    }
}
