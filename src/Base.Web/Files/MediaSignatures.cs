namespace Base.Web.Files;

/// <summary>
/// The signatures of sound, video and HEIC files (FILE-02). <see cref="FileKinds.Sniff"/> asks only about a head that is NOT text, so no text, HTML, SVG or script is ever one of these. Where a signature is short (MP3), more of the head is checked; where the
/// head does not hold what would decide, the answer is null (binary). Nothing is decoded.
/// </summary>
internal static class MediaSignatures
{
    public static string? Sniff(ReadOnlySpan<byte> head)
    {
        if (IsMp3Tag(head) || IsMp3Frame(head)) return "audio/mpeg";
        if (head.Length >= 16 && head[..4].SequenceEqual("RIFF"u8) && head.Slice(8, 4).SequenceEqual("WAVE"u8) && Printable(head.Slice(12, 4))) return "audio/wav";
        if (head.StartsWith("OggS"u8)) return Ogg(head);
        if (head.StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3])) return Ebml(head);
        return IsoMedia(head);
    }

    private static bool Printable(ReadOnlySpan<byte> four) => !four.ContainsAnyExceptInRange((byte)0x20, (byte)0x7E);

    // an ID3v2 tag: version 2 to 4, no unknown flag, a size of four 7-bit bytes
    private static bool IsMp3Tag(ReadOnlySpan<byte> h) =>
        h.Length >= 10 && h.StartsWith("ID3"u8) && h[3] is >= 2 and <= 4 && h[4] != 0xFF && (h[5] & 0x0F) == 0 && ((h[6] | h[7] | h[8] | h[9]) & 0x80) == 0;

    // a file without a tag starts with a frame: layer III only (FF FE, the mark of UTF-16 text, is layer I), a real bit rate and sample rate, and the next frame where the head reaches it
    private static bool IsMp3Frame(ReadOnlySpan<byte> h)
    {
        var length = FrameLength(h);
        if (length == 0 || h.Length < Math.Min(length, FileKinds.HeadBytes)) return false;
        if (h.Length < length + 4) return true;
        var next = h[length..];
        return FrameLength(next) != 0 && next[1] == h[1] && (next[2] & 0x0C) == (h[2] & 0x0C);
    }

    private static int FrameLength(ReadOnlySpan<byte> h)
    {
        if (h.Length < 4 || h[0] != 0xFF || h[1] is not (0xFB or 0xFA or 0xF3 or 0xF2 or 0xE3 or 0xE2)) return 0;
        int bit = h[2] >> 4, rate = (h[2] >> 2) & 3;
        if (bit is 0 or 15 || rate == 3 || (h[3] & 3) == 2) return 0;
        var version1 = (h[1] & 0x18) == 0x18;
        ReadOnlySpan<int> kbit = version1 ? [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320] : [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];
        ReadOnlySpan<int> hz = [44100, 48000, 32000];
        var sample = hz[rate] >> (version1 ? 0 : (h[1] & 0x18) == 0x10 ? 1 : 2);
        return (version1 ? 144 : 72) * kbit[bit] * 1000 / sample + ((h[2] >> 1) & 1);
    }

    // the first page of an Ogg stream names its codec in its first packet
    private static string? Ogg(ReadOnlySpan<byte> h)
    {
        if (h.Length < 27 || h[4] != 0 || (h[5] & 0x02) == 0) return null;
        var start = 27 + h[26];
        if (h.Length < start) return null;
        var packet = h[start..];
        return packet.StartsWith("OpusHead"u8) || packet.StartsWith("\u0001vorbis"u8) ? "audio/ogg" : null;
    }

    // WebM and Matroska: the DocType says which; a WebM is sound only when its whole list of tracks is in the head and names sound and no picture
    private static string? Ebml(ReadOnlySpan<byte> h)
    {
        var header = h[..Math.Min(h.Length, 64)];
        var at = header.IndexOf((ReadOnlySpan<byte>)[0x42, 0x82]);
        if (at < 0 || at + 3 > header.Length || (header[at + 2] & 0x80) == 0) return null;
        var length = header[at + 2] & 0x7F;
        if (at + 3 + length > header.Length) return null;
        var type = header.Slice(at + 3, length).TrimEnd((byte)0);
        if (type.SequenceEqual("matroska"u8)) return "video/x-matroska";
        if (!type.SequenceEqual("webm"u8)) return null;
        var tracks = h.IndexOf((ReadOnlySpan<byte>)[0x16, 0x54, 0xAE, 0x6B]);
        if (tracks >= 0 && Vint(h[(tracks + 4)..], out var width, out var size) && size <= h.Length - tracks - 4 - width)
        {
            var list = h.Slice(tracks + 4 + width, (int)size);
            if (list.IndexOf("A_"u8) >= 0 && list.IndexOf("V_"u8) < 0) return "audio/webm";
        }
        return "video/webm";
    }

    // an EBML length: the leading zeros of the first byte say how many bytes it has
    private static bool Vint(ReadOnlySpan<byte> h, out int width, out long value)
    {
        width = 0;
        value = 0;
        if (h.Length == 0 || h[0] == 0) return false;
        width = System.Numerics.BitOperations.LeadingZeroCount((uint)h[0]) - 23;
        if (h.Length < width) return false;
        value = h[0] & (0xFF >> width);
        for (var i = 1; i < width; i++) value = (value << 8) | h[i];
        return true;
    }

    // MP4 and its family (ISO base media): the first box is ftyp, whole in the head, and its brands say what it is
    private static string? IsoMedia(ReadOnlySpan<byte> h)
    {
        if (h.Length < 16 || !h.Slice(4, 4).SequenceEqual("ftyp"u8)) return null;
        var size = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(h);
        if (size < 16 || size > FileKinds.HeadBytes || size % 4 != 0 || size > h.Length) return null;
        var major = h.Slice(8, 4);
        if (major.SequenceEqual("qt  "u8)) return "video/quicktime";
        if (major.SequenceEqual("M4A "u8) || major.SequenceEqual("M4B "u8)) return "audio/mp4";
        if (major.SequenceEqual("heic"u8) || major.SequenceEqual("heix"u8)) return "image/heic";
        if (major.SequenceEqual("mif1"u8) || major.SequenceEqual("msf1"u8))
        {
            // AVIF uses the same container brand and is not HEIF
            var heic = false;
            for (var i = 16; i < size; i += 4)
            {
                var brand = h.Slice(i, 4);
                if (brand.SequenceEqual("avif"u8) || brand.SequenceEqual("avis"u8)) return null;
                heic |= brand.SequenceEqual("heic"u8) || brand.SequenceEqual("heix"u8);
            }
            return heic && major.SequenceEqual("mif1"u8) ? "image/heic" : "image/heif";
        }
        foreach (var brand in VideoBrands)
            if (major.SequenceEqual(brand)) return "video/mp4";
        return null;
    }

    private static readonly byte[][] VideoBrands = [.. new[] { "isom", "iso2", "iso4", "iso5", "iso6", "mp41", "mp42", "avc1", "M4V ", "dash", "mmp4", "MSNV" }.Select(System.Text.Encoding.ASCII.GetBytes)];
}
