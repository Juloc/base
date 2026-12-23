namespace Base.Ui;

/// <summary>The words a window's program may be given (decision 966, <see cref="DeskFrame.Asks"/>): the microphone, reading the clipboard, and sound without a press. Anything else is left out, here and again in the browser (DeskOpenFilter.js).</summary>
public static class DeskAsks
{
    public const string Microphone = "microphone", ClipboardRead = "clipboard-read", Autoplay = "autoplay";

    private static readonly string[] Known = [Microphone, ClipboardRead, Autoplay];

    internal static IReadOnlyList<string> Clean(string? words) => [.. (words ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(Known.Contains).Distinct(StringComparer.Ordinal)];
}
