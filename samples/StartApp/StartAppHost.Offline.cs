using Base.Web;

namespace StartApp;

/// <summary>
/// The offline list of the start app (decision 908): the example of an offline set. It is the start app's own, like its flows: <c>scripts/new-app.sh</c> copies neither this file nor the page and services of the list.
/// </summary>
public static partial class StartAppHost
{
    /// <summary>The flag that gives the start app an offline list at <c>/quick-list</c>: its entries can be opened, ticked and added without a network. Off by default.</summary>
    public const string OfflineDemoFlag = "--offline-demo";

    /// <summary>All an app writes besides its three services and its page.</summary>
    public static OfflineSet QuickList => new("quick", "/quick-list", "nav.items", typeof(Items.ReadQuickList))
    {
        Actions = [new("tick", typeof(Items.TickQuickList)), new("add", typeof(Items.AddQuickList))],
    };

    static partial void AddOfflineDemo(string[] args, ref BaseAppOptions definition)
    {
        if (args.Contains(OfflineDemoFlag)) definition = definition with { Offline = [QuickList] };
    }
}
