namespace Base.Ui;

/// <summary>What stands between a person and connecting an outside account (decision 1054, <c>ReadOutsideWay</c>).</summary>
public enum OutsideWayKind
{
    /// <summary>There is a client: the button works.</summary>
    Ready,

    /// <summary>The app is linked to the hub but holds no right for Google there.</summary>
    NeedsHubRight,

    /// <summary>The app holds the right, the hub gives no client now.</summary>
    HubHasNone,

    /// <summary>No hub: the app's own client has to be set up.</summary>
    NoHub,
}

/// <summary>The way to connecting at a provider. The hub's name and address are the stored link's, the guide's address is the app's own.</summary>
/// <param name="MayAllow">The person holds the settings' permission: they get the button, others are told to ask.</param>
public sealed record OutsideWay(OutsideWayKind Kind, bool MayAllow, string? Hub = null, string? HubUrl = null, string? GuidePath = null)
{
    /// <summary>The app's own name, for the sentence about the AI.</summary>
    public string? App { get; init; }
}

/// <summary>
/// One sentence and one key for what is missing before an account can be connected (decision 1054); nothing when the way is <see cref="OutsideWayKind.Ready"/>. With <see cref="Ai"/> as the provider it is about the app's link to the AI (decision 1059,
/// <c>AiState.Way</c>).
/// </summary>
public sealed class OutsideMissing(OutsideWay way, string provider) : IComponent
{
    /// <summary>The name that stands for the AI instead of a provider.</summary>
    public const string Ai = "ai";

    public void Write(ref Html h)
    {
        if (way.Kind == OutsideWayKind.Ready) return;
        var name = provider.Length > 0 ? char.ToUpperInvariant(provider[0]) + provider[1..] : provider;
        var ai = provider == Ai;
        var (text, key) = way.Kind switch
        {
            _ when ai && way.Kind != OutsideWayKind.NeedsHubRight => ("outside.ai_missing", way.MayAllow && way.GuidePath is { } link ? new LinkButton(link, "outside.ai_link", ButtonKind.Primary) { IconName = Ic.Link } : null),
            OutsideWayKind.NeedsHubRight => (ai ? "outside.ai_missing" : "outside.need_right", way.MayAllow ? new LinkButton("/settings/outside/" + Uri.EscapeDataString(provider) + "/allow", "outside.allow", ButtonKind.Primary) : null),
            OutsideWayKind.HubHasNone => ("outside.hub_none", way.HubUrl is { } url ? new LinkButton(url.TrimEnd('/') + "/settings/google", "outside.open_hub", ButtonKind.Primary) { NewTab = true } : null),          // the hub's own page of its Google client,
            _ => ("outside.not_set_up", way.MayAllow && way.GuidePath is { } guide ? new LinkButton(guide, "outside.guide", ButtonKind.Primary) : null),
        };
        var parts = new List<IComponent> { new El(Tag.P, new Say(text, ("name", ai ? way.App ?? "" : name))) };
        if (key is not null) parts.Add(key);
        else if (ai || way.Kind != OutsideWayKind.HubHasNone) parts.Add(new Muted("outside.ask_admin"));
        new El(Tag.Div, [.. parts]).Class("stack").Write(ref h);
    }
}
