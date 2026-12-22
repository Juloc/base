using Base.Ui;

namespace Base.Web.Catalogue;

internal static partial class CatalogueExamples
{
    [Example("Media", "Picture tiles", "Tiles with a picture, a title and a quiet line on it (decision 931), each one link: two in a row on a phone, four from 1800 px, else as many as fit from 230 px. The pictures are lazy and come from this server.", typeof(PictureTiles), typeof(PictureTile), Wide = true)]
    private static IComponent PictureTilesExample()
    {
        // show
        return new PictureTiles(
            new PictureTile("/base/catalog?tile=1", "/base/catalog/sample/photo-1.svg", "Songs", "24 songs"),
            new PictureTile("/base/catalog?tile=2", "/base/catalog/sample/photo-2.svg", "Finger plays", "11"),
            new PictureTile("/base/catalog?tile=3", "/base/catalog/sample/photo-3.svg", "Movement games", "8"),
            new PictureTile("/base/catalog?tile=4", "/base/catalog/sample/photo-1.svg", "Stories", "15"),
            new PictureTile("/base/catalog?tile=5", "/base/catalog/sample/photo-2.svg", "Crafts", "6"));
        // end
    }

    [Example("Media", "Song sheet", "A song with the chords above their syllables (decision 931). Lines wrap between words and a word keeps its chords; copying gives only the words and a screen reader hears only the words. ShowChords = false writes none; Stage = true is the large centred size for a step stage.", typeof(SongSheet), typeof(SongSection), typeof(SongPart), Wide = true)]
    private static IComponent SongSheetExample()
    {
        // show
        return new SongSheet(
        [
            new SongSection("Verse 1",
            [
                [new("C", "Twin"), new(null, "kle, "), new(null, "twin"), new(null, "kle, "), new("F", "lit"), new(null, "tle "), new("C", "star,")],
                [new("F", "How "), new(null, "I "), new("C", "won"), new(null, "der "), new("G7", "what "), new(null, "you "), new("C", "are!")],
            ]),
            new SongSection("Verse 2",
            [
                [new("C", "Up "), new("F", "above "), new("C", "the "), new("G7", "world so high,")],
                [new(null, "Like a diamond in the sky.")],
            ]),
        ]);
        // end
    }

    [Example("Parts with script", "Step stage", "Steps one at a time on a page that fills the screen (decision 931): close, \"1 of 3 · Song\", the content, Back and Next. Every step has its own address, so without script Back and Next are links; with script the step changes in place, arrow keys, space, Escape and a swipe work, and the screen stays on. On a page of its own it covers the screen (page.Door()); here it stands in its box.", typeof(StepStage), typeof(StageStep), Wide = true)]
    private static IComponent StepStageExample()
    {
        // show
        return new StepStage("/base/catalog?only=step-stage", "/base/catalog", null,
            new StageStep("Song", new SongSheet([new SongSection("Twinkle", [[new("C", "Twin"), new(null, "kle, "), new("F", "lit"), new(null, "tle "), new("C", "star")]])]) { Stage = true }),
            new StageStep("Finger play", new SongSheet([new SongSection(null, [[new(null, "Five little ducks went out one day.")]])]) { Stage = true }),
            new StageStep("Song", new SongSheet([new SongSection("Good night", [[new("G", "Good "), new("D7", "night, "), new("G", "sleep "), new(null, "tight.")]])]) { Stage = true }));
        // end
    }

    [Example("Parts with script", "Keep awake", "Keeps the screen on while the page is open (decision 931), for a cooking page or a stage. The tag shows only while the lock is really held; without script, without the Wake Lock API or when the browser refuses, nothing shows and nothing fails.", typeof(KeepAwake))]
    private static IComponent KeepAwakeExample()
    {
        // show
        return new KeepAwake();
        // end
    }
}
