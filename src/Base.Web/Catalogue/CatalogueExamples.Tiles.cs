using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>Tiles that are one link, the linked tiles of a widget, the buttons of a form and of a row (decision 939).</summary>
internal static partial class CatalogueExamples
{
    [Example("Lists", "Link tiles", "Cards that are one link each, as many beside each other as fit (one column on a phone). The title's link covers the whole card; the address under it is a link of its own that opens in a new tab, or plain text. Lead and badge at the top, content (a meter) and a quiet foot. For small tiles of a list use RowList with the Tiles variant.", typeof(LinkTile), typeof(TileGrid))]
    private static IComponent LinkTilesExample()
    {
        // show
        return new TileGrid(
            new LinkTile("/base/catalog", "blog")
            {
                Lead = new Lead(Ic.Globe, "c"), Badge = Badge.OfText("Online", BadgeKind.Ok),
                Address = "blog.example.com", AddressHref = "https://blog.example.com/",
                Content = [new Meter(48, 200) { LabelText = "Space", Text = "48 kB · 5 files" }], Foot = new Text("changed 4 minutes ago"),
            },
            new LinkTile("/base/catalog", "shop-for-everything-and-more-today")
            {
                Lead = new Lead(Ic.Globe, "c"), Badge = Badge.OfText("Draft", BadgeKind.Info),
                Address = "shop-for-everything-and-more-today.example.com",
                Content = [new Meter(2, 200) { LabelText = "Space", Text = "2 kB · 3 files" }], Foot = new Text("changed yesterday"),
            },
            new LinkTile("/base/catalog", "recipes") { Lead = new Lead(Ic.Globe, "c"), Content = [new Muted("catalog.tiles.no_address") { Inline = true }] });
        // end
    }

    [Example("Frame", "Widget link and rows", "What fills a widget tile when it leads somewhere, always in a new tab: WidgetLink makes the whole tile one link (with something beside its content, a ring), WidgetRows a few rows that are links of their own above the link of the head.", typeof(WidgetLink), typeof(WidgetRows), typeof(WidgetRow))]
    private static IComponent WidgetLinksExample()
    {
        // show
        var today = new WidgetEntry("kata", "Kata", "today", "Today", [WidgetSize.Wide], "/base/catalog",
            new WidgetLink("/base/catalog", new WidgetNumber(new Text("12"), new Text("8 due, 4 new"))) { Aside = new Ring(6, 10) { LabelKey = "catalog.tiles.goal" } });
        var sites = new WidgetEntry("pages", "Pages", "sites", "Sites", [WidgetSize.Wide], "/base/catalog",
            new WidgetRows("/base/catalog", new Text("Sites"),
                new WidgetRow("/base/catalog", "shop-for-everything-and-more-today", Badge.OfText("No route", BadgeKind.Danger)),
                new WidgetRow("/base/catalog", "photo-album", Badge.OfText("No certificate", BadgeKind.Wait)),
                new WidgetRow("/base/catalog", "blog", Badge.OfText("Online", BadgeKind.Ok))));
        return new El(Tag.Div,
            new WidgetFrame(today, WidgetSize.Wide, "/base/catalog"),
            new WidgetFrame(sites, WidgetSize.Wide, "/base/catalog")).Class("wg-showcase");
        // end
    }

    [Example("Forms", "Buttons of a form and of a row", "FormActions puts the buttons at the foot of a form at the right. A ListRow with EndButtons keeps the buttons of its end together at the right, also when they go under the text on a phone.", typeof(FormActions), typeof(ListRow))]
    private static IComponent ButtonPlacesExample()
    {
        // show
        return new El(Tag.Div,
            new RowList(new ListRow(new Lead(Ic.Clock), new Text("12 December, 14:05"), new Text("Changed with a script: 3 files added, 12 changed, 1 removed"),
                new PostButton("/base/catalog", "common.back") { Kind = ButtonKind.Outline, IconName = Ic.Refresh }) { EndButtons = true }),
            new Form("/base/catalog", new FormActions(Button.Primary("common.save", Ic.Check)))).Class("stack");
        // end
    }
}
