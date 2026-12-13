namespace Base.Ui;

/// <summary>The addresses of the files an app reaches by place and path (decisions 685 to 687, FILE-07, FILE-08). The doors are listed with their proofs in <c>RawDoors.PathFiles</c> of the web module; the page behind <see cref="SharePattern"/> is <c>PathSharePage</c>.</summary>
public static class PathFilePaths
{
    /// <summary>The door of a thumbnail: GET with the session, <c>?place=&amp;path=</c> (see <see cref="Thumb"/>).</summary>
    public const string ThumbRoute = "/paths/thumb";

    /// <summary>The public page of a link (no account, no script needed) and the public door of its bytes.</summary>
    public const string SharePattern = "/s/{token}", ShareFilePattern = "/s/{token}/file";

    /// <summary>The JSON doors of a person's own links: <c>POST</c> makes one (place, path, days 1, 7 or 30), <c>GET</c> lists them (<c>?place=&amp;path=</c>), <c>DELETE</c> of <see cref="LinkOne"/> takes one back.</summary>
    public const string Links = "/api/path-links", LinkOne = "/api/path-links/{id}";

    /// <summary>The thumbnail of the picture at <paramref name="path"/> of <paramref name="place"/>; 404 when there is none (a folder, no picture, refused).</summary>
    public static string Thumb(string place, string path) => $"{ThumbRoute}?place={Uri.EscapeDataString(place)}&path={Uri.EscapeDataString(path)}";

    /// <summary>The address a link has; the token comes from the service that made the link and is shown once.</summary>
    public static string Share(string token) => "/s/" + Uri.EscapeDataString(token);

    /// <summary>The bytes of a link (always a download; a picture may be shown with <see cref="ShareFile"/> <c>inline</c>).</summary>
    public static string ShareFile(string token, bool inline = false) => "/s/" + Uri.EscapeDataString(token) + "/file" + (inline ? "?inline=1" : "");

    /// <summary>One link of the person's own, for the DELETE.</summary>
    public static string Link(Guid id) => $"{Links}/{id}";
}
