using Base.Ui;

namespace Base.Web.Catalogue;

internal static partial class CatalogueExamples
{
    [Example("Media", "Photo grid", "Pictures by day in their real shapes (decision 920): a row is filled by the pictures' own proportions, without a fixed height, without cropping and without a style attribute; the last row is not stretched and nothing moves while the pictures load. A tile is a link to the picture, with a heart for a favourite, a play mark and length for a video, and a calm placeholder of the right shape while its thumbnail is not ready. Choosing is the mechanism of the day list: a check box on every tile and the buttons under the grid send a plain form without script; with script Select shows the boxes and a bar shows the count. From 900 px short days stand side by side. A day with a null title is a block without a heading, for an album.", typeof(PhotoGrid), typeof(PhotoDay), typeof(PhotoTile), Wide = true)]
    private static IComponent PhotoGridExample()
    {
        // show
        static PhotoTile Tile(int picture, int width, int height, string alt) =>
            new("/base/catalog?photo=" + picture, "/base/catalog/sample/photo-" + picture + ".svg", alt, width, height) { Value = "p" + picture };
        return new PhotoGrid(
        [
            new PhotoDay("Today", "Tuesday, 22 December",
            [
                Tile(1, 640, 480, "Snow by the house"), Tile(3, 480, 640, "A walk in the woods") with { Favourite = true }, Tile(2, 800, 450, "The lake") with { Length = "0:42" },
                Tile(1, 640, 480, "Lights in the window"), Tile(2, 800, 450, "Evening sky") with { Ready = false },
            ]),
            new PhotoDay("Sunday", "20 December", [Tile(2, 800, 450, "Over the hills"), Tile(3, 480, 640, "By the door"), Tile(1, 640, 480, "The garden")]),
        ])
        {
            Selection = PhotoGrid.Choose(Here, "photo", new BulkAction("common.delete", "delete", Ic.Trash, ButtonKind.QuietDanger)),
        };
        // end
    }

    [Example("Media", "Year rail", "The jump rail of the years beside a photo grid: plain links, set in at the right from 900 px and not shown below it; the page keeps room for it, so it never covers a picture (here it stands in its box).", typeof(YearRail))]
    private static IComponent YearRailExample()
    {
        // show
        return new YearRail([("2026", "/base/catalog?year=2026"), ("2025", "/base/catalog?year=2025"), ("2024", "/base/catalog?year=2024"), ("2023", "/base/catalog?year=2023")], current: "2026");
        // end
    }

    [Example("Media", "Memory row", "The big picture card with up to four smaller ones above the pictures: picture, title, a line and one link each. The fourth and fifth card show from 1800 px; on a phone only the big one shows.", typeof(MemoryRow), typeof(MemoryCard), Wide = true)]
    private static IComponent MemoryRowExample()
    {
        // show
        return new MemoryRow(
            new MemoryCard("/base/catalog?memory=1", "/base/catalog/sample/photo-2.svg", "Today 3 years ago: at the sea", "32 pictures · 22 December 2023"),
            new MemoryCard("/base/catalog?memory=2", "/base/catalog/sample/photo-1.svg", "Snow week", "1 year ago · 18"),
            new MemoryCard("/base/catalog?memory=3", "/base/catalog/sample/photo-3.svg", "Autumn 2026", "The best · 24"),
            new MemoryCard("/base/catalog?memory=4", "/base/catalog/sample/photo-2.svg", "Birthdays", "Every year · 41"),
            new MemoryCard("/base/catalog?memory=5", "/base/catalog/sample/photo-1.svg", "Balloons", "Summer 2024 · 15"));
        // end
    }
}
