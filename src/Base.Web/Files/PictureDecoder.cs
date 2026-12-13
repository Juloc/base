using Microsoft.Extensions.Logging;
using NetVips;

namespace Base.Web.Files;

/// <summary>
/// The one limited way pictures are decoded (FILE-06, FILE-08, decision 410): used by <see cref="FileThumbnails"/> for the files the base stores and by <see cref="PathThumbs"/> for the files an app reaches by path. An image decoder is the largest parser a server runs on bytes a stranger chose, so it
/// runs only with the smallest door open: only the four loaders FILE-02 detects (every other loader of libvips, SVG, PDF, HEIC, TIFF and more, is blocked for the whole process), the header is read first and a picture above its limit (<see cref="PictureLimits"/>) is refused before one pixel is decoded,
/// one thread and a small cache. The caller cancels a job that runs longer than <see cref="Timeout"/>.
/// </summary>
internal static class PictureDecoder
{
    public const int Side = 256, Quality = 80;

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    /// <summary>The loaders that may run, by the file (a thumbnail is made from a path): FILE-02's four types. Everything else of <c>VipsForeignLoad</c> is blocked, also these four from a buffer or a stream (the names are the concrete classes: unblocking a parent does not reach them).</summary>
    private static readonly string[] Loaders = ["VipsForeignLoadPngFile", "VipsForeignLoadJpegFile", "VipsForeignLoadNsgifFile", "VipsForeignLoadWebpFile"];

    private static readonly object InitLock = new();
    private static bool _ready, _broken;

    /// <summary>The WebP bytes of the picture at <paramref name="path"/>, or null above the pixel cap. The header is read first (lazy open: no pixel is decoded), then libvips shrinks while it loads, so a large picture is never held whole. Throws for a file that is no picture of the four types.</summary>
    public static byte[]? Render(string path, CancellationToken ct)
    {
        using (var head = Image.NewFromFile(path, access: Enums.Access.Sequential, failOn: Enums.FailOn.Error))
            if (!PictureLimits.Allows(head.Width, head.Height, head.Get("vips-loader") as string)) return null;
        using var thumb = Image.Thumbnail(path, Side, Side, Enums.Size.Down, failOn: Enums.FailOn.Error);
        thumb.SetProgress(new Progress<int>(), ct);       // a cancelled token stops the evaluation
        return thumb.WebpsaveBuffer(q: Quality, keep: Enums.ForeignKeep.None);
    }

    /// <summary>Sets the limits of libvips once for the process (they are global): the loaders, one thread, a small cache. False when the native library does not load; the caller then makes no thumbnails (and says so once).</summary>
    public static bool Ready(ILogger log)
    {
        lock (InitLock)
        {
            if (_ready) return true;
            if (_broken) return false;
            try
            {
                NetVips.NetVips.BlockUntrusted = true;
                Operation.Block("VipsForeignLoad", true);
                foreach (var loader in Loaders) Operation.Block(loader, false);
                NetVips.NetVips.Concurrency = 1;
                Cache.Max = 10;
                Cache.MaxMem = 64 * 1024 * 1024;
                Cache.MaxFiles = 4;
                _ready = true;
            }
            catch (Exception e)
            {
                _broken = true;
                log.LogWarning(e, "libvips did not load: pictures get no thumbnails.");
            }
            return _ready;
        }
    }
}
