namespace Base.Ui;

/// <summary>
/// The glyphs of the layered app icon (<see cref="AppIconArt"/>), drawn here once, in one place: each on a 64 px grid (the drawing stays inside 6 to 58), few shapes, rounded corners, nothing thin. A glyph is three strings of SVG parts:
/// <c>Back</c> (the light body: a page, a house, a box), <c>Mark</c> (what is drawn on the body: it is cut out of the body in the one-colour icon) and <c>Free</c> (parts of their own that stand beside or over the body: a badge, a pencil).
/// Colours are written <c>@p</c> (the app's hue), <c>@d</c> (deeper), <c>@m</c> (middle tint), <c>@l</c> (light tint), <c>@w</c> (white) and at most two fixed accents: <c>@g</c> green, <c>@r</c> coral, <c>@y</c> amber, <c>@b</c> blue,
/// so a glyph works for every hue. No text in any glyph.
/// </summary>
public static class AppGlyphs
{
    /// <summary>One glyph: its three parts of SVG (see the class).</summary>
    public sealed record Glyph(string Back, string Mark, string Free = "");

    private static readonly Dictionary<string, Glyph> All = new(StringComparer.Ordinal)
    {
        // the desk: a house holding four tiles
        ["julos"] = new(
            """<path d="M32 9 55 27V48a7 7 0 0 1-7 7H16a7 7 0 0 1-7-7V27Z" fill="@l" stroke="@l" stroke-width="4" stroke-linejoin="round"/>""",
            """<rect x="17" y="30" width="14" height="10" rx="3.5" fill="@p"/><rect x="33" y="30" width="14" height="10" rx="3.5" fill="@b"/><rect x="17" y="43" width="14" height="10" rx="3.5" fill="@r"/><rect x="33" y="43" width="14" height="10" rx="3.5" fill="@g"/>"""
            + """<rect x="21.5" y="33" width="5" height="4" rx="1.2" fill="@w"/><circle cx="40" cy="33.6" r="1.8" fill="@w"/><path d="M37 38.5a3 3 0 0 1 6 0Z" fill="@w"/><rect x="21.5" y="47" width="5" height="3.6" rx="1.2" fill="@w"/><circle cx="37" cy="48" r="1.6" fill="@w"/><circle cx="43.5" cy="46" r="1.6" fill="@w"/><circle cx="43.5" cy="50.5" r="1.6" fill="@w"/>"""),

        // the assistant: a friendly robot head in a speech bubble, with a sparkle
        ["ai"] = new(
            """<rect x="12" y="23" width="40" height="29" rx="13" fill="@l" stroke="@l" stroke-width="3"/><path d="M19 49 14 58 28 52Z" fill="@l" stroke="@l" stroke-width="3" stroke-linejoin="round"/>""",
            """<rect x="6" y="33" width="6" height="11" rx="3" fill="@p"/><rect x="52" y="33" width="6" height="11" rx="3" fill="@p"/><circle cx="24" cy="36" r="3.8" fill="@p"/><circle cx="40" cy="36" r="3.8" fill="@p"/><path d="M26 43.5q6 5 12 0" fill="none" stroke="@p" stroke-width="3.4" stroke-linecap="round"/><circle cx="19" cy="43" r="2.6" fill="@r" fill-opacity=".55"/><circle cx="45" cy="43" r="2.6" fill="@r" fill-opacity=".55"/>""",
            """<path d="M32 4q1.4 7.6 8 9-6.6 1.4-8 9-1.4-7.6-8-9 6.6-1.4 8-9Z" fill="@y" stroke="@y" stroke-width="2" stroke-linejoin="round"/>"""),

        // to-do: a page with ticked and open rows
        ["todo"] = new(
            """<rect x="12" y="9" width="40" height="46" rx="10" fill="@l"/>""",
            """<rect x="18" y="16" width="10" height="10" rx="3" fill="@g"/><path d="M20.4 21l2 2 3.4-4" fill="none" stroke="@w" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"/><rect x="32" y="18" width="14" height="5" rx="2.5" fill="@p"/>"""
            + """<rect x="18" y="30" width="10" height="10" rx="3" fill="@g"/><path d="M20.4 35l2 2 3.4-4" fill="none" stroke="@w" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"/><rect x="32" y="32" width="14" height="5" rx="2.5" fill="@p"/>"""
            + """<rect x="18" y="44" width="10" height="7" rx="3" fill="@m"/><rect x="32" y="45" width="10" height="5" rx="2.5" fill="@m"/>"""),

        // notes: a ring notebook with a pencil
        ["notes"] = new(
            """<rect x="14" y="8" width="34" height="48" rx="9" fill="@l"/>""",
            """<rect x="8" y="14" width="11" height="5.5" rx="2.75" fill="@b"/><rect x="8" y="26" width="11" height="5.5" rx="2.75" fill="@b"/><rect x="8" y="38" width="11" height="5.5" rx="2.75" fill="@b"/><rect x="24" y="17" width="17" height="5" rx="2.5" fill="@p"/><rect x="24" y="28" width="17" height="5" rx="2.5" fill="@p"/><rect x="24" y="39" width="10" height="5" rx="2.5" fill="@m"/>""",
            """<g transform="rotate(35 47 40)"><rect x="42.5" y="21" width="9" height="25" rx="3" fill="@y"/><path d="M42.5 46h9L47 55Z" fill="@l" stroke="@l" stroke-width="1.4" stroke-linejoin="round"/><path d="M45 52h4l-2 3.6Z" fill="@r"/></g>"""),

        // mail: an envelope with its flap
        ["mail"] = new(
            """<rect x="7" y="15" width="50" height="35" rx="10" fill="@l"/>""",
            """<path d="M13 22 32 37.5 51 22" fill="none" stroke="@p" stroke-width="5.2" stroke-linecap="round" stroke-linejoin="round"/>""",
            """<circle cx="51" cy="17" r="6.2" fill="@r" stroke="@w" stroke-width="2.6"/>"""),

        // calendar: a month page with two rings and day squares
        ["calendar"] = new(
            """<rect x="8" y="13" width="48" height="43" rx="10" fill="@l"/>""",
            """<rect x="8" y="13" width="48" height="16" rx="8" fill="@p"/><rect x="19" y="6" width="6" height="12" rx="3" fill="@d"/><rect x="39" y="6" width="6" height="12" rx="3" fill="@d"/><rect x="16" y="35" width="8" height="7" rx="2.4" fill="@m"/><rect x="28" y="35" width="8" height="7" rx="2.4" fill="@m"/><rect x="40" y="35" width="8" height="7" rx="2.4" fill="@r"/><rect x="16" y="45" width="8" height="7" rx="2.4" fill="@m"/><rect x="28" y="45" width="8" height="7" rx="2.4" fill="@m"/>"""),

        // caddy: a gate arch, a globe and a shield
        ["caddy"] = new(
            """<circle cx="32" cy="33" r="13" fill="@m"/>""",
            """<path d="M13 55V31a19 19 0 0 1 38 0V55" fill="none" stroke="@p" stroke-width="7.5" stroke-linecap="round"/><path d="M19.5 33h25M32 20.5v25" fill="none" stroke="@w" stroke-width="2.6" stroke-linecap="round"/><ellipse cx="32" cy="33" rx="5.5" ry="13" fill="none" stroke="@w" stroke-width="2.6"/>""",
            """<path d="M42 38 53 42v8q0 6-11 10-11-4-11-10v-8Z" fill="@g" stroke="@w" stroke-width="2.6" stroke-linejoin="round"/><path d="M37.5 49.5l3.3 3.3 5.4-6" fill="none" stroke="@w" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/>"""),

        // docker: a server stack with an app box coming down
        ["docker"] = new(
            """<rect x="9" y="37" width="46" height="9.5" rx="4.75" fill="@l"/><rect x="9" y="48.5" width="46" height="9.5" rx="4.75" fill="@l"/>""",
            """<circle cx="16" cy="41.75" r="2.2" fill="@g"/><circle cx="16" cy="53.25" r="2.2" fill="@g"/><rect x="36" y="40" width="13" height="3.5" rx="1.75" fill="@m"/><rect x="36" y="51.5" width="13" height="3.5" rx="1.75" fill="@m"/>""",
            """<rect x="19" y="19" width="26" height="15" rx="5" fill="@p"/><rect x="24" y="22.5" width="6" height="3.6" rx="1.3" fill="@w"/><rect x="34" y="22.5" width="6" height="3.6" rx="1.3" fill="@w"/><rect x="24" y="27.7" width="6" height="3.6" rx="1.3" fill="@w"/><rect x="34" y="27.7" width="6" height="3.6" rx="1.3" fill="@w"/><path d="M32 4.5V14M27.5 10.5 32 15l4.5-4.5" fill="none" stroke="@b" stroke-width="4.2" stroke-linecap="round" stroke-linejoin="round"/>"""),

        // pages: a browser window with a globe
        ["pages"] = new(
            """<rect x="7" y="11" width="44" height="37" rx="9" fill="@l"/>""",
            """<rect x="7" y="11" width="44" height="12" rx="6" fill="@p"/><circle cx="14.5" cy="17" r="2" fill="@w"/><circle cx="21" cy="17" r="2" fill="@w"/><circle cx="27.5" cy="17" r="2" fill="@w"/><rect x="14" y="29" width="23" height="5" rx="2.5" fill="@p"/><rect x="14" y="38" width="14" height="5" rx="2.5" fill="@m"/>""",
            """<circle cx="45" cy="44" r="12.5" fill="@b" stroke="@w" stroke-width="3"/><path d="M33 44h24M45 32v24" fill="none" stroke="@w" stroke-width="2.4" stroke-linecap="round"/><ellipse cx="45" cy="44" rx="5.5" ry="12.5" fill="none" stroke="@w" stroke-width="2.4"/>"""),

        // jularr: a house with a screen and a shelf of boxes
        ["jularr"] = new(
            """<path d="M32 6 54 23V35a5 5 0 0 1-5 5H15a5 5 0 0 1-5-5V23Z" fill="@l" stroke="@l" stroke-width="4" stroke-linejoin="round"/>""",
            """<rect x="18" y="22" width="28" height="15" rx="4.5" fill="@p"/><path d="M29.5 25.8 37.5 29.5 29.5 33.2Z" fill="@w" stroke="@w" stroke-width="2.2" stroke-linejoin="round"/><rect x="9" y="51" width="46" height="6" rx="3" fill="@p"/>""",
            """<rect x="14" y="43" width="7" height="9" rx="2.2" fill="@r"/><rect x="23" y="43" width="7" height="9" rx="2.2" fill="@y"/><rect x="32" y="43" width="7" height="9" rx="2.2" fill="@r"/><rect x="41" y="43" width="7" height="9" rx="2.2" fill="@y"/>"""),

        // remote: a monitor with a window on it
        ["remote"] = new(
            """<rect x="8" y="9" width="48" height="36" rx="9" fill="@l"/>""",
            """<rect x="13.5" y="14.5" width="37" height="25" rx="4.5" fill="@p"/><circle cx="19.5" cy="20" r="2" fill="@r"/><circle cx="25.5" cy="20" r="2" fill="@y"/><rect x="18" y="26" width="22" height="3.8" rx="1.9" fill="@w"/><rect x="18" y="32" width="14" height="3.8" rx="1.9" fill="@w"/>""",
            """<rect x="27.5" y="45" width="9" height="6" rx="1" fill="@p"/><rect x="19" y="50" width="26" height="6" rx="3" fill="@p"/>"""),

        // nas: a storage box with three bays, a wifi sign and a light
        ["nas"] = new(
            """<rect x="8" y="30" width="48" height="26" rx="9" fill="@l"/>""",
            """<rect x="15.5" y="35" width="9.5" height="13" rx="3" fill="@p"/><rect x="27.25" y="35" width="9.5" height="13" rx="3" fill="@p"/><rect x="39" y="35" width="9.5" height="13" rx="3" fill="@p"/><circle cx="20.25" cy="51.8" r="1.9" fill="@g"/><circle cx="32" cy="51.8" r="1.9" fill="@g"/><circle cx="43.75" cy="51.8" r="1.9" fill="@g"/>""",
            """<path d="M20.5 14.5A15 15 0 0 1 43.5 14.5M26 20A8 8 0 0 1 38 20" fill="none" stroke="@b" stroke-width="4.2" stroke-linecap="round"/><circle cx="32" cy="25.5" r="3.2" fill="@b"/>"""),

        // files: a folder with a sheet sticking out
        ["files"] = new(
            """<path d="M8 20a6 6 0 0 1 6-6h10l6 6h20a6 6 0 0 1 6 6v26a6 6 0 0 1-6 6H14a6 6 0 0 1-6-6Z" fill="@l" stroke="@m" stroke-width="1.5"/>""",
            """<rect x="15" y="17" width="32" height="24" rx="4.5" fill="@w" stroke="@m" stroke-width="2.5"/><rect x="21" y="23" width="18" height="3.6" rx="1.8" fill="@m"/><rect x="21" y="30" width="12" height="3.6" rx="1.8" fill="@m"/>""",
            """<rect x="8" y="30" width="48" height="26" rx="8" fill="@m"/><rect x="16" y="42" width="22" height="4" rx="2" fill="@w" fill-opacity=".8"/>"""),

        // finance: rising bars with a coin
        ["finance"] = new(
            """<rect x="8" y="50" width="48" height="6" rx="3" fill="@l"/>""",
            """<rect x="11" y="33" width="11" height="19" rx="3.5" fill="@m"/><rect x="26.5" y="23" width="11" height="29" rx="3.5" fill="@p"/><rect x="42" y="12" width="11" height="40" rx="3.5" fill="@g"/>""",
            """<circle cx="17" cy="17" r="9" fill="@y" stroke="@w" stroke-width="2.6"/><circle cx="17" cy="17" r="3.2" fill="none" stroke="@w" stroke-width="2.4"/>"""),

        // paper: a document with a folded corner
        ["paper"] = new(
            """<path d="M20 7h18l14 14v27a9 9 0 0 1-9 9H20a9 9 0 0 1-9-9V16a9 9 0 0 1 9-9Z" fill="@l"/>""",
            """<path d="M38 7v10a5 5 0 0 0 5 5h9Z" fill="@p"/><rect x="18" y="29" width="28" height="5" rx="2.5" fill="@p"/><rect x="18" y="38.5" width="28" height="5" rx="2.5" fill="@m"/><rect x="18" y="48" width="16" height="5" rx="2.5" fill="@m"/>"""),

        // receipts: a till slip, a magnifier and a tick
        ["receipts"] = new(
            """<path d="M12 8h30v44l-5-3.5-5 3.5-5-3.5-5 3.5-5-3.5Z" fill="@l" stroke="@l" stroke-width="4" stroke-linejoin="round"/>""",
            """<rect x="18" y="17" width="16" height="4.5" rx="2.25" fill="@p"/><rect x="18" y="26" width="12" height="4.5" rx="2.25" fill="@m"/><rect x="18" y="35" width="9" height="4.5" rx="2.25" fill="@m"/>""",
            """<circle cx="40" cy="41" r="9.5" fill="@w" fill-opacity=".85" stroke="@p" stroke-width="4.5"/><path d="M47.5 48.5 55 56" fill="none" stroke="@p" stroke-width="5.5" stroke-linecap="round"/><circle cx="47" cy="15" r="8" fill="@r" stroke="@w" stroke-width="2.4"/><path d="M43.2 15.2l2.8 2.8 5-5.6" fill="none" stroke="@w" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/>"""),

        // salary: a pay slip with a euro coin
        ["salary"] = new(
            """<path d="M16 7h20l12 12v32a7 7 0 0 1-7 7H16a7 7 0 0 1-7-7V14a7 7 0 0 1 7-7Z" fill="@l"/>""",
            """<path d="M36 7v8a4 4 0 0 0 4 4h8Z" fill="@p"/><rect x="16" y="26" width="20" height="4.5" rx="2.25" fill="@p"/><rect x="16" y="35" width="13" height="4.5" rx="2.25" fill="@m"/>""",
            """<circle cx="45" cy="45" r="13" fill="@g" stroke="@w" stroke-width="3"/><path d="M49.5 39.5a7.5 7.5 0 1 0 0 11M38.5 43.5h9M38.5 47.5h9" fill="none" stroke="@w" stroke-width="2.8" stroke-linecap="round"/>"""),

        // purchases: a bag with a heart and a plus
        ["purchases"] = new(
            """<rect x="10" y="22" width="44" height="34" rx="10" fill="@l"/>""",
            """<path d="M22 28v-7a10 10 0 0 1 20 0v7" fill="none" stroke="@p" stroke-width="4.6" stroke-linecap="round"/><path d="M32 51C23 45 20 40.5 20 37a5.5 5.5 0 0 1 12-1.5 5.5 5.5 0 0 1 12 1.5c0 3.5-3 8-12 14Z" fill="@r"/>""",
            """<circle cx="48" cy="50" r="8.5" fill="@g" stroke="@w" stroke-width="2.6"/><path d="M48 45.5v9M43.5 50h9" fill="none" stroke="@w" stroke-width="3" stroke-linecap="round"/>"""),

        // products: a plug, a light bulb and a device
        ["products"] = new(
            """<rect x="27" y="36" width="30" height="19" rx="7" fill="@l"/>""",
            """<rect x="33" y="43" width="16" height="5" rx="2.5" fill="@p"/>""",
            """<circle cx="42" cy="20" r="10" fill="@y"/><rect x="37" y="28.5" width="10" height="5.5" rx="2.7" fill="@p"/><rect x="7" y="29" width="18" height="14" rx="5" fill="@b"/><rect x="11" y="22" width="3.6" height="8" rx="1.8" fill="@b"/><rect x="18" y="22" width="3.6" height="8" rx="1.8" fill="@b"/><path d="M16 43v4a6 6 0 0 0 6 6h6" fill="none" stroke="@b" stroke-width="4" stroke-linecap="round"/>"""),

        // photos: two stacked pictures with a sun and hills
        ["photos"] = new(
            """<rect x="19" y="7" width="38" height="34" rx="8" fill="@m"/><rect x="8" y="16" width="42" height="38" rx="9" fill="@l"/>""",
            """<path d="M11 50l12-14 8 9 6-6 10 11v3H11Z" fill="@p"/>""",
            """<circle cx="20" cy="27" r="4.5" fill="@y"/>"""),

        // cookbook: a ring book with a fork and a spoon
        ["cookbook"] = new(
            """<rect x="12" y="7" width="42" height="50" rx="9" fill="@p"/>""",
            """<path d="M25.5 16v8a3.5 3.5 0 0 0 7 0v-8M29 16v8.5M29 28v16" fill="none" stroke="@w" stroke-width="2.8" stroke-linecap="round"/><ellipse cx="42" cy="21" rx="4.2" ry="5.5" fill="@w"/><path d="M42 26v18" fill="none" stroke="@w" stroke-width="3.2" stroke-linecap="round"/>""",
            """<rect x="6" y="14" width="10" height="4.5" rx="2.25" fill="@l"/><rect x="6" y="26" width="10" height="4.5" rx="2.25" fill="@l"/><rect x="6" y="38" width="10" height="4.5" rx="2.25" fill="@l"/><rect x="18" y="51" width="32" height="4" rx="2" fill="@l"/>"""),

        // health: a heart with a pulse inside a ring
        ["health"] = new(
            """<path d="M32 49C18 40 14 33 14 27a9 9 0 0 1 18-3 9 9 0 0 1 18 3c0 6-4 13-18 22Z" fill="@l" stroke="@l" stroke-width="2" stroke-linejoin="round"/>""",
            """<path d="M18.5 33h8l3-6.5 5 12 3-5.5h7" fill="none" stroke="@p" stroke-width="3.8" stroke-linecap="round" stroke-linejoin="round"/>""",
            """<circle cx="32" cy="32" r="25" fill="none" stroke="@g" stroke-width="4.5"/>"""),

        // life: a winding path to a flag
        ["life"] = new(
            "",
            "",
            """<path d="M14 50H36a8 8 0 0 0 0-16H26a8 8 0 0 1 0-16h8" fill="none" stroke="@w" stroke-width="6.5" stroke-linecap="round" stroke-linejoin="round"/><circle cx="13" cy="50" r="5" fill="@y"/><rect x="35" y="6" width="4" height="17" rx="2" fill="@d"/><path d="M39 7.5l14 5-14 5Z" fill="@r" stroke="@r" stroke-width="2.5" stroke-linejoin="round"/>"""),

        // meter: a dial with a number window, a drop, a flame and a bolt, and a camera
        ["meter"] = new(
            """<circle cx="29" cy="29" r="22" fill="@l" stroke="@m" stroke-width="2"/>""",
            """<rect x="16" y="14" width="26" height="10" rx="3.5" fill="@p"/><rect x="19" y="17" width="4" height="4" rx="1" fill="@w"/><rect x="25" y="17" width="4" height="4" rx="1" fill="@w"/><rect x="31" y="17" width="4" height="4" rx="1" fill="@w"/>""",
            """<path d="M19 30c-3 4-4 5.5-4 7.5a4 4 0 0 0 8 0c0-2-1-3.5-4-7.5Z" fill="@b"/><path d="M29 29.5c1 3 5 5 5 9a5 5 0 0 1-10 0c0-2 1-3 2-4 0 2 1 3 2 3 0-3 0-5 1-8Z" fill="@r"/><path d="M40 30l-5 8h4l-1 6 6-9h-4Z" fill="@y" stroke="@y" stroke-width="1" stroke-linejoin="round"/><rect x="42" y="42" width="17" height="14" rx="4.5" fill="@p" stroke="@w" stroke-width="2.6"/><circle cx="50.5" cy="49" r="4" fill="@w"/>"""),

        // home: a house with a wifi sign
        ["home"] = new(
            """<path d="M32 8 55 27V50a6 6 0 0 1-6 6H15a6 6 0 0 1-6-6V27Z" fill="@l" stroke="@l" stroke-width="4" stroke-linejoin="round"/>""",
            """<circle cx="32" cy="47" r="3.6" fill="@p"/><path d="M24 40a11 11 0 0 1 16 0M19 34.5a18 18 0 0 1 26 0" fill="none" stroke="@p" stroke-width="4" stroke-linecap="round"/>"""),

        // renovate: a paint roller over a small house
        ["renovate"] = new(
            """<path d="M32 33 55 49V51a5 5 0 0 1-5 5H14a5 5 0 0 1-5-5V49Z" fill="@l" stroke="@l" stroke-width="3.5" stroke-linejoin="round"/>""",
            """<rect x="25" y="42" width="14" height="10" rx="3" fill="@p"/>""",
            """<rect x="7" y="6" width="38" height="11" rx="5.5" fill="@p"/><path d="M45 11.5h6a3 3 0 0 1 3 3V24H32v4" fill="none" stroke="@b" stroke-width="3.6" stroke-linecap="round" stroke-linejoin="round"/><rect x="28.5" y="27" width="7" height="11" rx="3.5" fill="@y"/>"""),

        // piano: an upright piano front with white and black keys
        ["piano"] = new(
            """<rect x="7" y="6" width="50" height="47" rx="9" fill="@l"/>""",
            """<rect x="13" y="12" width="38" height="11" rx="3.5" fill="@p"/><rect x="12" y="27" width="40" height="20" rx="4" fill="@p"/>""",
            """<g fill="@w"><rect x="14" y="29" width="5.2" height="16" rx="1.4"/><rect x="20.2" y="29" width="5.2" height="16" rx="1.4"/><rect x="26.4" y="29" width="5.2" height="16" rx="1.4"/><rect x="32.6" y="29" width="5.2" height="16" rx="1.4"/><rect x="38.8" y="29" width="5.2" height="16" rx="1.4"/><rect x="45" y="29" width="5" height="16" rx="1.4"/></g><g fill="@d"><rect x="17.4" y="29" width="3.6" height="9.5" rx="1.2"/><rect x="23.6" y="29" width="3.6" height="9.5" rx="1.2"/><rect x="35.8" y="29" width="3.6" height="9.5" rx="1.2"/><rect x="42" y="29" width="3.6" height="9.5" rx="1.2"/></g><rect x="12" y="53" width="8" height="6" rx="3" fill="@p"/><rect x="44" y="53" width="8" height="6" rx="3" fill="@p"/>"""),

        // kata: a speech bubble with a palm and an open book
        ["kata"] = new(
            """<rect x="6" y="7" width="40" height="29" rx="11" fill="@l"/><path d="M14 33 10 43 24 35Z" fill="@l" stroke="@l" stroke-width="3" stroke-linejoin="round"/>""",
            """<path d="M16 31h22" fill="none" stroke="@y" stroke-width="4" stroke-linecap="round"/><path d="M27 30l1.5-11" fill="none" stroke="@p" stroke-width="3" stroke-linecap="round"/><ellipse cx="21" cy="17.5" rx="6.5" ry="2.8" transform="rotate(-25 21 17.5)" fill="@g"/><ellipse cx="34" cy="17.5" rx="6.5" ry="2.8" transform="rotate(25 34 17.5)" fill="@g"/><ellipse cx="27.5" cy="13.5" rx="3" ry="5.5" fill="@g"/>""",
            """<path d="M28 44q8-3 14 1v14q-6-4-14-1Z" fill="@l" stroke="@p" stroke-width="2.6" stroke-linejoin="round"/><path d="M42 45q6-4 14-1v14q-8-3-14 1Z" fill="@r" stroke="@r" stroke-width="2.6" stroke-linejoin="round"/>"""),

        // drive: a cloud with an arrow up
        ["drive"] = new(
            """<path d="M18 48a11 11 0 0 1-1-22 15 15 0 0 1 29 2 10 10 0 0 1 1 20Z" fill="@l" stroke="@l" stroke-width="3" stroke-linejoin="round"/>""",
            """<path d="M32 44V28M25.5 34.5 32 28l6.5 6.5" fill="none" stroke="@b" stroke-width="4.6" stroke-linecap="round" stroke-linejoin="round"/>"""),

        // pantry: two jars with lids and labels on a shelf
        ["pantry"] = new(
            """<rect x="10" y="22" width="22" height="29" rx="8" fill="@l" stroke="@m" stroke-width="2"/><rect x="35" y="29" width="19" height="22" rx="7" fill="@m"/>""",
            """<rect x="14" y="31" width="14" height="11" rx="3.5" fill="@m"/><circle cx="21" cy="36.5" r="3" fill="@r"/><rect x="38.5" y="36" width="12" height="8" rx="3" fill="@l"/>""",
            """<rect x="11" y="14" width="20" height="9" rx="4" fill="@p"/><rect x="36" y="23" width="17" height="7" rx="3.5" fill="@d"/><rect x="6" y="50" width="52" height="7" rx="3.5" fill="@p"/>"""),

        // kita: three building blocks
        ["kita"] = new(
            "",
            "",
            """<rect x="8" y="35" width="22" height="22" rx="6" fill="@r"/><rect x="34" y="35" width="22" height="22" rx="6" fill="@b"/><rect x="21" y="9" width="22" height="22" rx="6" fill="@y"/><circle cx="19" cy="46" r="3.5" fill="@w"/><circle cx="45" cy="46" r="3.5" fill="@w"/><circle cx="32" cy="20" r="3.5" fill="@w"/>"""),

        // drift: three flowing lines
        ["drift"] = new(
            "",
            "",
            """<path d="M8 20c8-9 14 9 24 0s16-9 24 0" fill="none" stroke="@w" stroke-width="6.5" stroke-linecap="round"/><path d="M8 33c8-9 14 9 24 0s16-9 24 0" fill="none" stroke="@l" stroke-width="6.5" stroke-linecap="round"/><path d="M8 46c8-9 14 9 24 0s16-9 24 0" fill="none" stroke="@m" stroke-width="6.5" stroke-linecap="round"/>"""),

        // universe: a ringed planet and stars
        ["universe"] = new(
            """<circle cx="32" cy="32" r="16" fill="@m"/>""",
            """<circle cx="26" cy="27" r="3" fill="@l"/><circle cx="37" cy="38" r="2.2" fill="@l"/>""",
            """<ellipse cx="32" cy="32" rx="26" ry="8.5" transform="rotate(-20 32 32)" fill="none" stroke="@b" stroke-width="4.2"/><path d="M11 6q.8 4 5 5-4.2 1-5 5-.8-4-5-5 4.2-1 5-5Z" fill="@y"/><path d="M52 44q.8 4 5 5-4.2 1-5 5-.8-4-5-5 4.2-1 5-5Z" fill="@y"/>"""),
    };

    // the colour each glyph has by default (an angle of the colour wheel): the hue of the owner's reference where it gives one (JulOS violet, AI blue, To-Do green, Notes amber, Mail coral, Calendar coral-red, Caddy cyan, Docker blue, Pages amber,
    // Jularr violet, Remote violet, NAS green), a fitting one for the rest; BaseAppOptions.IconHue replaces it
    private static readonly Dictionary<string, int> Hues = new(StringComparer.Ordinal)
    {
        ["julos"] = 295, ["ai"] = 255, ["todo"] = 150, ["notes"] = 85, ["mail"] = 35, ["calendar"] = 22, ["caddy"] = 205, ["docker"] = 262, ["pages"] = 85, ["jularr"] = 305, ["remote"] = 280, ["nas"] = 155,
        ["files"] = 68, ["finance"] = 175, ["paper"] = 235, ["receipts"] = 15, ["salary"] = 160, ["purchases"] = 355, ["products"] = 270, ["photos"] = 92, ["cookbook"] = 45, ["health"] = 168, ["life"] = 290,
        ["meter"] = 215, ["home"] = 38, ["renovate"] = 288, ["piano"] = 350, ["kata"] = 190, ["drive"] = 245, ["pantry"] = 130, ["kita"] = 105, ["drift"] = 228, ["universe"] = 302,
    };

    /// <summary>The colour (hue, 0 to 359) the glyph has unless the app names one; null for an unknown id.</summary>
    public static int? DefaultHue(string? id) => id is not null && Hues.TryGetValue(id, out var h) ? h : null;

    /// <summary>The ids of the glyphs, in the order of the guide.</summary>
    public static IReadOnlyCollection<string> Ids => All.Keys;

    /// <summary>Whether <paramref name="id"/> names a glyph of this file.</summary>
    public static bool Has(string? id) => id is not null && All.ContainsKey(id);

    /// <summary>The glyph, or null for an unknown id (the app then draws its outline icon, <see cref="AppIconArt"/>).</summary>
    public static Glyph? Get(string? id) => id is not null && All.TryGetValue(id, out var g) ? g : null;
}
