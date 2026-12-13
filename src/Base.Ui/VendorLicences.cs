using System.Reflection;
using System.Text;

namespace Base.Ui;

/// <summary>A browser library of someone else that an app ships (decision 420) with its version and its licence text (decision 702).</summary>
public sealed record VendoredLibrary(string Name, string Version, string Licence);

/// <summary>
/// The licence and the version of every vendored library travel with it (CODE-06, decision 702): a library with files under <c>assets/v/&lt;library&gt;/</c> has the embedded resources <c>vendor/&lt;library&gt;/LICENSE</c>
/// and <c>vendor/&lt;library&gt;/VERSION</c>. They are read at start; a library without one, a licence without files, a VERSION of more than one line or over 200 characters and a LICENSE over 64 KiB or not UTF-8 stop the
/// start (as a vendored file of a wrong name does), so no library is shipped without its licence. The two files live outside <c>assets/</c>, so the asset address never serves them; the page <c>/settings/licences</c> shows them.
/// </summary>
public static class VendorLicences
{
    /// <summary>The longest VERSION text, in characters.</summary>
    public const int VersionMaxChars = 200;

    /// <summary>The largest LICENSE, in bytes.</summary>
    public const int LicenceMaxBytes = 64 * 1024;

    /// <summary>Reads the libraries of the assemblies (name order); throws <see cref="InvalidOperationException"/> naming the library when one is not complete or not valid.</summary>
    public static IReadOnlyList<VendoredLibrary> Read(IEnumerable<Assembly> assemblies) =>
        Read(assemblies.SelectMany(a => a.GetManifestResourceNames().Select(n => (n, (Func<Stream>)(() => a.GetManifestResourceStream(n)!)))));

    internal static IReadOnlyList<VendoredLibrary> Read(IEnumerable<(string Name, Func<Stream> Open)> resources)
    {
        var files = new HashSet<string>(StringComparer.Ordinal);
        var licences = new Dictionary<string, Func<Stream>>(StringComparer.Ordinal);
        var versions = new Dictionary<string, Func<Stream>>(StringComparer.Ordinal);
        foreach (var (name, open) in resources)
        {
            if (name.StartsWith("assets/v/", StringComparison.Ordinal))
            {
                var rest = name["assets/v/".Length..];
                var slash = rest.IndexOf('/');
                if (slash > 0) files.Add(rest[..slash]);
            }
            else if (name.StartsWith("vendor/", StringComparison.Ordinal))
            {
                var parts = name.Split('/');
                var ok = parts.Length == 3 && parts[1].Length is > 0 and <= 80 && parts[1][0] != '.' && parts[1].All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-') && parts[2] is "LICENSE" or "VERSION";
                if (!ok) throw new InvalidOperationException($"The vendor file '{name}' is not vendor/<library>/LICENSE or vendor/<library>/VERSION.");
                var target = parts[2] == "LICENSE" ? licences : versions;
                if (!target.TryAdd(parts[1], open)) throw new InvalidOperationException($"The {parts[2]} of the library '{parts[1]}' exists twice.");
            }
        }

        foreach (var name in licences.Keys.Concat(versions.Keys).Where(n => !files.Contains(n)).Distinct().Order(StringComparer.Ordinal))
            throw new InvalidOperationException($"The library '{name}' has a LICENSE or VERSION but no files under assets/v/{name}/.");

        var result = new List<VendoredLibrary>();
        foreach (var name in files.Order(StringComparer.Ordinal))
        {
            if (!licences.TryGetValue(name, out var openLicence)) throw new InvalidOperationException($"The vendored library '{name}' has no LICENSE (vendor/{name}/LICENSE).");
            if (!versions.TryGetValue(name, out var openVersion)) throw new InvalidOperationException($"The vendored library '{name}' has no VERSION (vendor/{name}/VERSION).");
            result.Add(new VendoredLibrary(name, ReadVersion(name, openVersion), ReadLicence(name, openLicence)));
        }
        return result;
    }

    private static byte[] Bytes(Func<Stream> open, int max)
    {
        using var stream = open();
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int n;
        while ((n = stream.Read(buffer)) > 0)
        {
            ms.Write(buffer, 0, n);
            if (ms.Length > max) break;
        }
        return ms.ToArray();
    }

    private static string ReadLicence(string name, Func<Stream> open)
    {
        var bytes = Bytes(open, LicenceMaxBytes);
        if (bytes.Length > LicenceMaxBytes) throw new InvalidOperationException($"The LICENSE of the library '{name}' is larger than {LicenceMaxBytes} bytes.");
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); }
        catch (ArgumentException) { throw new InvalidOperationException($"The LICENSE of the library '{name}' is not UTF-8 text."); }
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException($"The LICENSE of the library '{name}' is empty.");
        return text;
    }

    private static string ReadVersion(string name, Func<Stream> open)
    {
        var bytes = Bytes(open, VersionMaxChars * 4 + 8);
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); }
        catch (ArgumentException) { throw new InvalidOperationException($"The VERSION of the library '{name}' is not UTF-8 text."); }
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        var line = text.TrimEnd('\r', '\n');                    // one line, with or without its line end
        if (line.Length == 0 || line.Contains('\n') || line.Contains('\r')) throw new InvalidOperationException($"The VERSION of the library '{name}' must be one line.");
        if (line.Length > VersionMaxChars) throw new InvalidOperationException($"The VERSION of the library '{name}' is longer than {VersionMaxChars} characters.");
        if (line.Any(char.IsControl)) throw new InvalidOperationException($"The VERSION of the library '{name}' has a control character.");
        return line;
    }
}
