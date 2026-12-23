using System.Text.RegularExpressions;
using Base.Service;
using Base.Ui;

namespace Base.Tests;

/// <summary>The time zone picker (decision 985): every zone of the system once, in its part of the world, with the offset it has on that day.</summary>
public class ZoneChoiceTests
{
    [Fact]
    public void Every_zone_of_the_system_is_listed_once_and_stands_in_its_part_of_the_world()
    {
        var all = Zones.All;
        Assert.True(all.Count > 300, "the system's list of zones is missing: " + all.Count);
        Assert.Equal(all.Count, all.Select(e => e.Id).Distinct().Count());
        var part = all.ToDictionary(e => e.Id, e => e.Part);
        Assert.Equal(Zones.Group.Europe, part["Europe/Berlin"]);
        Assert.Equal(Zones.Group.Europe, part["Atlantic/Reykjavik"]);
        Assert.Equal(Zones.Group.NorthAmerica, part["America/New_York"]);
        Assert.Equal(Zones.Group.NorthAmerica, part["America/Mexico_City"]);
        Assert.Equal(Zones.Group.SouthAmerica, part["America/Sao_Paulo"]);
        Assert.Equal(Zones.Group.SouthAmerica, part["America/Argentina/Buenos_Aires"]);
        Assert.Equal(Zones.Group.Asia, part["Asia/Tokyo"]);
        Assert.Equal(Zones.Group.Africa, part["Africa/Cairo"]);
        Assert.Equal(Zones.Group.Oceania, part["Australia/Sydney"]);
        Assert.Equal(Zones.Group.Oceania, part["Pacific/Auckland"]);
    }

    private static string Render(DateTimeOffset now, IComponent c)
    {
        var texts = Base.Ui.Texts.Load(typeof(Page).Assembly)["de"];
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        var h = new Html(buffer, texts, format: new FormatContext(TimeZoneInfo.Utc, now));
        c.Write(ref h);
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    [Theory]
    [InlineData("2026-01-15T12:00:00Z", 60, -180, 330, -300, "UTC+1")]
    [InlineData("2026-07-15T12:00:00Z", 120, -180, 330, -240, "UTC+2")]
    public void The_offsets_follow_summer_time_and_each_zone_of_the_page_is_an_option_once(string at, int berlin, int saoPaulo, int kolkata, int newYork, string said)
    {
        var html = Render(DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture), new ZoneChoice("zone", "settings.zone", FormState.Empty, "Europe/Berlin") { WithDevice = true });
        int Offset(string id) => int.Parse(Regex.Match(html, $"<option value=\"{id}\"[^>]*data-o=\"(-?\\d+)\"").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(berlin, Offset("Europe/Berlin"));
        Assert.Equal(saoPaulo, Offset("America/Sao_Paulo"));
        Assert.Equal(kolkata, Offset("Asia/Kolkata"));
        Assert.Equal(newYork, Offset("America/New_York"));
        Assert.Contains("Berlin (" + said.Replace("+", "&#x2B;") + ")</option>", html.Replace("+", "&#x2B;"));
        var values = Regex.Matches(html, "<option value=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(values.Count, values.Distinct().Count());
        Assert.Equal(Zones.All.Count + 2, values.Count);       // every zone, "as this device" and UTC
        Assert.Equal(7, Regex.Matches(html, "<optgroup label=").Count);
        Assert.Contains("class=\"zflag zf-de\"", html);       // the field shows the flag of what is chosen
    }

    [Fact]
    public void A_name_that_is_not_on_the_list_stays_chosen_and_a_city_is_written_as_the_language_says_it()
    {
        var html = Render(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero), new ZoneChoice("zone", "settings.zone", FormState.Empty, "Asia/Calcutta"));
        Assert.Contains("<option value=\"Asia/Calcutta\" selected", html);
        Assert.Contains(">Wien (UTC", html);
        Assert.Equal("UTC\u22123", ZoneChoice.Offset(-180));
        Assert.Equal("UTC+5:30", ZoneChoice.Offset(330));
        Assert.Equal("UTC\u00b10", ZoneChoice.Offset(0));
    }
}
