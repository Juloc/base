namespace Base.Web;

/// <summary>One picture for the AI (AI-01): its media type (<c>image/png</c>, <c>image/jpeg</c>, <c>image/webp</c> or <c>image/gif</c>) and its bytes.</summary>
public sealed record AiImage(string MediaType, byte[] Data);

/// <summary>Which pictures the AI call takes (AI-01): one to four, each of one of four types.</summary>
internal static class AiImages
{
    public const int MaxCount = 4;

    public static readonly string[] Types = ["image/png", "image/jpeg", "image/webp", "image/gif"];

    /// <summary>The cheap check before anything is sent: one to four pictures with bytes, each of a declared type of <see cref="Types"/>.</summary>
    public static bool Acceptable(IReadOnlyList<AiImage>? images) =>
        images is not null && images.Count is >= 1 and <= MaxCount && images.All(i => i is not null && i.Data is { Length: > 0 } && Array.IndexOf(Types, i.MediaType) >= 0);
}
