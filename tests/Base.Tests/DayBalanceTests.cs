using Base.Ui;

namespace Base.Tests;

/// <summary>DayBalance: the amount at the end of a day, quiet when expected, with a warning icon and its words when an alert text is given.</summary>
public class DayBalanceTests
{
    private static string Render(IComponent c) => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts());

    private const string Alert = "<svg class=\"icon\" aria-hidden=\"true\" focusable=\"false\"><use href=\"/a/test/icons.svg#alert\"></use></svg>";

    [Fact]
    public void A_balance_is_the_amount_in_its_tone() =>
        Assert.Equal("<span class=\"day-balance\"><span class=\"money out\">-5,00 €</span></span>", Render(new DayBalance("-5,00 €", MoneyTone.Out)));

    [Fact]
    public void An_expected_balance_is_marked_quiet_and_keeps_the_text_the_app_gave() =>
        Assert.Equal("<span class=\"day-balance expected\"><span class=\"money\">expected 9,00 €</span></span>", Render(new DayBalance("expected 9,00 €", MoneyTone.Plain, expected: true)));

    [Fact]
    public void An_alert_text_adds_a_warning_icon_with_it_as_title_and_label_and_nothing_when_empty()
    {
        Assert.Equal("<span class=\"day-balance\"><span class=\"money\">1,00 €</span><span class=\"day-balance-alert\" role=\"img\" title=\"Overdrawn &amp; late\" aria-label=\"Overdrawn &amp; late\">" + Alert + "</span></span>",
            Render(new DayBalance("1,00 €", MoneyTone.Plain, alertText: "Overdrawn & late")));
        Assert.DoesNotContain("day-balance-alert", Render(new DayBalance("1,00 €", MoneyTone.Plain, alertText: "")));
    }
}
