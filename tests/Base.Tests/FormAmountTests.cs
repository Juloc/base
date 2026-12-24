using Base.Ui;

namespace Base.Tests;

/// <summary>FormControl.Amount: the large field with the currency beside it stays a plain text field, keeps what was typed after a failed post, and is refused for another kind.</summary>
public class FormAmountTests
{
    private static string Render(IComponent c)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var h = new Html(buffer, HtmlWriterTests.Texts([("t.amount", "Amount")]), "form-token");
        c.Write(ref h);
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Fact]
    public void The_amount_is_a_text_field_for_figures_with_the_currency_beside_it()
    {
        var html = Render(new FormControl("amount", "t.amount", FormState.Empty, start: "24,90").Amount("<€>"));
        Assert.Contains("<div class=\"amount-field\"><input class=\"input\" id=\"f-amount\" name=\"amount\" type=\"text\" value=\"24,90\"", html);
        Assert.Contains("autocomplete=\"off\" inputmode=\"decimal\"", html);
        Assert.Contains("<span class=\"amount-unit\">&lt;€&gt;</span></div>", html);
    }

    [Fact]
    public void A_field_without_it_is_written_as_before_and_another_kind_is_refused()
    {
        Assert.DoesNotContain("amount-", Render(new FormControl("amount", "t.amount", FormState.Empty)));
        Assert.Throws<InvalidOperationException>(() => new FormControl("n", "t.amount", FormState.Empty, ControlKind.Number).Amount("€"));
    }
}
