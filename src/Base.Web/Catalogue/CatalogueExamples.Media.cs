using Base.Ui;

namespace Base.Web.Catalogue;

/// <summary>The parts of a media app: poster cards, rows, ranks, the banner and the bar of kinds. Example data only (made-up titles, no pictures: the card shows its quiet tile with the kind's icon).</summary>
internal static partial class CatalogueExamples
{
    private static MediaCard[] MediaSample() =>
    [
        new MediaCard("The Long Harbour", "/base/catalog") { Kind = "Series", Year = "2024", Overlay = "S1 E7, 12 min left", Progress = 64, Heart = new MediaHeart("/base/catalog", true), MenuItems = MediaMenu() },
        new MediaCard("Paper Lanterns of the Northern Coast, Part Two", "/base/catalog") { Kind = "Film", Year = "2021", Heart = new MediaHeart("/base/catalog", false) },
        new MediaCard("Volume 16", "/base/catalog") { Kind = "Manga", Year = "2019", KindIcon = Ic.Book, Overlay = "Volume 16", OverlayIcon = "book" },
        new MediaCard("Quiet Hours", "/base/catalog") { Kind = "Audiobook", Year = "2023", KindIcon = Ic.Headphones },
        new MediaCard("Signal Fires", "/base/catalog") { Kind = "Game", Year = "2025", KindIcon = Ic.Gamepad },
    ];

    private static MenuItem[] MediaMenu() => [MenuItem.Link(null, "/base/catalog", Ic.Plus, text: "Add to list"), MenuItem.Link(null, "/base/catalog", Ic.Check, text: "Mark as seen")];

    [Example("Lists", "Media card", "A poster card: the picture to the edge at 2:3 as a raised plate, an optional line at its foot (icon, words, progress bar), the heart at the top right (a post button, aria-pressed), under it up to two lines of title, then kind with year and the menu. The title is the card's one link, stretched over the whole card; heart, menu and check box are separate controls. Here: a card with progress and a liked heart, one with a long title (ellipsis after two lines), one with a check box in select mode, and one with a rank beside the picture. A card has no width of its own: it fills what its row or grid gives it.", typeof(MediaCard), typeof(MediaHeart))]
    private static IComponent MediaCardExample()
    {
        // show
        var cards = MediaSample();
        return new MediaRow(
            cards[0],
            cards[1],
            new MediaCard("Volume 16", "/base/catalog") { Kind = "Manga", Year = "2019", KindIcon = Ic.Book, Overlay = "Volume 16", OverlayIcon = "book", SelectName = "pick", Value = "16", Selecting = true, Selected = true },
            new MediaCard("Signal Fires", "/base/catalog") { Kind = "Game", Year = "2025", KindIcon = Ic.Gamepad, Rank = 4 });
        // end
    }

    [Example("Lists", "Media row", "A title, the link \"See all\" at the right and a row of cards: on a phone the cards scroll sideways (the kit's swipe, with its soft edge), from 600 px they wrap like the chips.", typeof(MediaRow))]
    private static IComponent MediaRowExample()
    {
        // show
        var cards = MediaSample();
        return new MediaRow(cards[0], cards[1], cards[2], cards[3], cards[4]) { Title = "Continue watching", AllHref = "/base/catalog" };
        // end
    }

    [Example("Lists", "Top ten list", "Numbered lines: the large rank number, a small poster, the title (the line's one link) and kind with year. An ordered list, so a screen reader says the number; two columns from 900 px.", typeof(RankList), typeof(RankItem))]
    private static IComponent MediaRankListExample()
    {
        // show
        return new RankList(null, new RankItem("The Long Harbour", "/base/catalog", Kind: "Series", Year: "2024"),
            new RankItem("Paper Lanterns", "/base/catalog", Kind: "Film", Year: "2021"),
            new RankItem("Volume 16", "/base/catalog", Kind: "Manga", Year: "2019", KindIcon: Ic.Book),
            new RankItem("Quiet Hours", "/base/catalog", Kind: "Audiobook", Year: "2023", KindIcon: Ic.Headphones),
            new RankItem("Signal Fires", "/base/catalog", Kind: "Game", Year: "2025", KindIcon: Ic.Gamepad)) { Title = "Top 10 today" };
        // end
    }

    [Example("Frame", "Media hero", "The banner of a page: the kit's plate with title, a short text and a main and a second button, and the backdrop beside it (above it on a phone), a raised plate like a poster. The words never lie on the picture.", typeof(MediaHero))]
    private static IComponent MediaHeroExample()
    {
        // show
        return new MediaHero("The Long Harbour", "A ferry line, one winter and the people who keep it running. New episodes every Friday.")
        {
            Primary = new LinkButton("/base/catalog", "catalog.media.play", true) { IconName = "play" },
            Secondary = new LinkButton("/base/catalog", "catalog.media.details", ButtonKind.Neutral),
        };
        // end
    }

    [Example("Actions", "Media kind bar", "The five kinds of media with icons as the kit's capsule: the current one is the white key on the set-in track, on a phone the bar scrolls sideways.", typeof(MediaKindBar), typeof(MediaKind))]
    private static IComponent MediaKindBarExample()
    {
        // show
        return new MediaKindBar(MediaKind.Read, ["/base/catalog", "/base/catalog", "/base/catalog", "/base/catalog", "/base/catalog"]);
        // end
    }
}
