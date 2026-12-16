using Base.Accounts;
using Base.Service;
using Base.Ui;
using Base.Web.Settings;
using Microsoft.Extensions.Logging;

namespace Base.Web;

/// <summary>
/// The guided setup of an app (decision 796): reads and writes the state (one installation setting, no table), asks the live checks of the steps and answers the page pipeline (<see cref="IShellSetup"/>). A singleton; it is there in every app, the steps are empty when the app declares none.
/// </summary>
internal sealed class SetupFrame(BaseAppOptions options, SettingsStore store, IServiceProvider root, ILogger<SetupFrame> log) : IShellSetup
{
    public const string Address = "/setup/steps";

    /// <summary>The value of the field "do" that hides the banner (a constant, so the scan of error codes does not mistake it for one).</summary>
    public const string DismissDo = "dismiss";

    private volatile bool _settled;       // started or hidden was seen once: the first visit asks nothing again until the next start

    public IReadOnlyList<SetupStep> Steps => options.Setup ?? [];

    public async ValueTask<SetupState> ReadAsync(CancellationToken ct) =>
        SetupPlan.Parse((await store.GetInstanceAsync(ct)).GetValueOrDefault(SetupPlan.SettingKey), Steps);

    public async ValueTask WriteAsync(SetupState state, CancellationToken ct) => await store.SetInstanceAsync(SetupPlan.SettingKey, SetupPlan.ToJson(state), ct);

    /// <summary>The keys of the steps whose check says done now. A check that throws counts as not done (and is logged by type only).</summary>
    public async ValueTask<IReadOnlySet<string>> DoneAsync(CancellationToken ct, string? onlyKey = null)
    {
        var done = new HashSet<string>(StringComparer.Ordinal);
        await using var call = new PlatformCall(root, ct, "127.0.0.1");
        foreach (var step in Steps)
        {
            if (onlyKey is not null && step.Key != onlyKey) continue;
            try { if (await step.Done(call)) done.Add(step.Key); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception e) { log.LogWarning("Setup step {Step}: the Done check failed ({Type}); it counts as not done.", step.Key, e.GetType().Name); }
        }
        return done;
    }

    private static bool IsAdmin(RequestScope scope) => scope.Allows(BasePermissions.Settings);

    public async ValueTask<string?> FirstVisitAsync(RequestScope scope, Caller caller, CancellationToken ct)
    {
        if (_settled || Steps.Count == 0 || !IsAdmin(scope)) return null;
        var state = await ReadAsync(ct);
        if (state.Started || state.Dismissed) { _settled = true; return null; }
        await WriteAsync(state with { Started = true }, ct);
        _settled = true;
        return Address;
    }

    public async ValueTask<IComponent?> BannerAsync(RequestScope scope, Caller caller, string path, string here, CancellationToken ct)
    {
        if (Steps.Count == 0 || !IsAdmin(scope) || path.StartsWith(Address, StringComparison.OrdinalIgnoreCase)) return null;
        var state = await ReadAsync(ct);
        if (!state.Started || state.Dismissed) return null;
        var done = await DoneAsync(ct);
        if (SetupPlan.Finished(Steps, done, state)) return null;
        return new El(Tag.Div, new Notice("",
            new Say("guide.banner", ("n", SetupPlan.DoneCount(Steps, done).ToString(System.Globalization.CultureInfo.InvariantCulture)), ("m", Steps.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))),
            new El(Tag.Div,
                new LinkButton(Address, "guide.banner_go", ButtonKind.Tonal) { IconName = Ic.Right, Mini = true },
                new Form(Address, new HiddenField("do", DismissDo), new HiddenField("back", here), new Button("guide.banner_hide", ButtonKind.Quiet) { })
                { Layout = "" }).Class("cluster"))).Class("setup-banner");
    }
}
