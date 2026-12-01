using Base.Service;

namespace Base.Ui;

/// <summary>
/// The small script that tells the server the zone of the person's device (<c>&lt;b-zone&gt;</c>, Zone.js). Without script a server cannot know it, so a person whose zone is "as this device" sees the installation's zone until the script has run once (<see cref="Zones"/>).
/// The element holds a hidden form to <c>/preferences</c> with the session's token (SEC-04) and one hidden field; with script it posts that form in the background when the browser's zone differs from the one the server knows (<c>data-known</c>), once per
/// tab and zone. No cookie, nothing in the address. The shell writes it on every page of a person on "as this device"; nothing shows.
/// </summary>
internal static class ZoneReporter
{
    private static readonly Attr DataKnown = Attr.Data("known");

    public static void Write(ref Html h, Caller caller)
    {
        if (caller.Zone != Zones.Device) return;
        h.Use("c/Zone.js");
        h.Open(Tag.BZone); h.Flag(Attr.Hidden); h.Set(DataKnown, caller.DeviceZone ?? "");
        Form.Begin(ref h, ShellFrame.PreferencesPath, "");
        h.Open(Tag.Input); h.Set(Attr.Type, "hidden"); h.Set(Attr.NameOf, Zones.DeviceKey); h.Set(Attr.Value, "");
        h.Close(Tag.Form);
        h.Close(Tag.BZone);
    }
}
