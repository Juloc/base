using System.Text;
using NetVips;

namespace Base.Web.Images;

/// <summary>
/// Draws the base's own app icon (a layered SVG made in code by <see cref="Base.Ui.AppIconArt"/>, never a file of a person) to a PNG with libvips (decision 760). The SVG loader of libvips is one of the untrusted ones that FILE-06 blocks for
/// every picture of a person, so it stays blocked: it is opened for the one concrete class that reads a BUFFER (uploads are read from files, never from a buffer) only for the moment of the call, under a lock, and closed again. Null when
/// libvips or its SVG reader is not there; the caller then draws the plain icon itself.
/// </summary>
internal static class IconRender
{
    private static readonly object Gate = new();
    private const string Loader = "VipsForeignLoadSvgBuffer";

    /// <summary>The PNG of an SVG whose view box is 128 units square, <paramref name="size"/> pixels a side; null when it cannot be drawn.</summary>
    public static byte[]? Png(string svg, int size)
    {
        lock (Gate)
        {
            if (!ImageSetup.Ready()) return null;
            try
            {
                Operation.Block(Loader, false);
                try
                {
                    using var image = Image.SvgloadBuffer(Encoding.UTF8.GetBytes(svg), scale: size / 128.0);
                    using var fitted = image.Width == size && image.Height == size ? image.Copy() : image.ThumbnailImage(size, height: size, size: Enums.Size.Force);
                    return fitted.PngsaveBuffer(compression: 9);
                }
                finally { Operation.Block(Loader, true); }
            }
            catch (Exception e) when (e is VipsException or DllNotFoundException or EntryPointNotFoundException) { return null; }
        }
    }
}
