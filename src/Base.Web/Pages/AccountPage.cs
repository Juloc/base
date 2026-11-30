using Base.Accounts;
using Base.Core;
using Base.Service;
using Base.Ui;

namespace Base.Web.Pages;

/// <summary>
/// The account of the signed-in person (0.x: the cards of <c>ui/account.js</c>): the password, the authenticator with the recovery codes left, the devices (this one marked; end one, end all others) and the history of the account as a
/// table. Every change is a page of its own with its own form (<c>/account/password</c>, <c>/account/authenticator</c>, the two device pages): this page only shows and leads there. A person who signed in through the hub has no password or
/// authenticator here, which the card says. Any signed-in person, whatever the role (<see cref="Permissions.Session"/>).
/// </summary>
/// <remarks>Budget: the three reads (recovery codes left, devices, history) are three services of their own, so the page makes three calls and, with the one trip of the caller, four trips. That is declared: one trip more than the default, for the clarity of three small services.</remarks>
[Page("/account", Permissions.Session)]
[Budget(Calls = 3, Trips = 4)]
internal sealed class AccountPage(ReadRecoveryLeft readRecovery, ReadDevices readDevices, ReadHistory readHistory, AppRoles roles) : Page
{
    private int _recoveryLeft;
    private IReadOnlyList<SessionListItem> _devices = [];
    private IReadOnlyList<AuditEntry> _history = [];
    private string _name = "", _role = "";
    private bool _viaHub;

    private static readonly Column<AuditEntry>[] HistoryColumns =
    [
        new("history.event", static (ref Html h, AuditEntry e) =>
        {
            var key = "history." + e.Event;
            if (e.Event == "login.failed") Badge.Write(ref h, key, "danger");
            else if (h.Texts.Has(key)) h.T(key);
            else h.Text(e.Event);       // an event the base has no words for stays readable as its code
        }),
        new("history.when", static (ref Html h, AuditEntry e) => h.Moment(e.At)) { PhoneHide = false },
        new("history.from", static (ref Html h, AuditEntry e) => { if (e.Ip is not null) h.Text(e.Ip); }) { From = ColumnFrom.M },
    ];

    public override async ValueTask Load(PageContext c)
    {
        _name = c.Caller!.Name;
        _role = c.Caller.Role;
        _viaHub = c.Caller.ViaHub;
        var recovery = await c.Run(readRecovery, default);
        var devices = await c.Run(readDevices, default);
        var history = await c.Run(readHistory, 15);
        if (!recovery.Ok) { c.Fail(recovery.Error!); return; }
        if (!devices.Ok) { c.Fail(devices.Error!); return; }
        if (!history.Ok) { c.Fail(history.Error!); return; }
        _recoveryLeft = recovery.Value;
        _devices = devices.Value;
        _history = history.Value;
    }

    public override void Define(PageBody page)
    {
        page.Title("account.title");
        var rows = new List<IComponent> { new ListRow(new Initial(_name), new Text(_name), new RoleName(roles, _role)) };
        if (_viaHub)
            rows.Add(new El(Tag.Li, new El(Tag.Div, new Notice("", new T("account.via_hub"))).Class("row")));
        else
        {
            rows.Add(new ListRow(new Lead(Ic.Lock), new T("account.password"), new T("account.password_sub"), new LinkButton("/account/password", "common.change", ButtonKind.Outline)));
            rows.Add(new ListRow(new Lead(Ic.Shield), new T("account.totp"), new RecoveryLeft(_recoveryLeft), new LinkButton("/account/authenticator", "account.totp_replace", ButtonKind.Outline)));
        }
        page.Add(new HeadedCard("account.security", null, new RowList([.. rows])));

        var devices = _devices.Select(d => (IComponent)new DeviceRow(d)).ToArray();
        IComponent? others = _devices.Count > 1 ? new LinkButton("/account/devices/end-others", "devices.end_others", ButtonKind.Quiet) : null;
        page.Add(new HeadedCard("devices.title", others, new RowList(devices)));

        page.Add(new HeadedCard("history.title", null, new Table<AuditEntry>(_history, HistoryColumns, "history.empty") { LabelKey = "history.title" }));
    }
}

/// <summary>"3 recovery codes left": the number, never the codes (AUTH-07).</summary>
internal sealed class RecoveryLeft(int n) : IComponent
{
    public void Write(ref Html h)
    {
        if (n == 1) h.T("account.recovery_left_one", ("n", n));
        else h.T("account.recovery_left", ("n", n));
    }
}

/// <summary>One device of the list: its icon, its name, when it was last seen and since when it is signed in, and "This device" or the way to end it.</summary>
internal sealed class DeviceRow(SessionListItem d) : IComponent
{
    private sealed class Sub(SessionListItem d) : IComponent
    {
        public void Write(ref Html h)
        {
            if (d.Current) h.T("devices.now"); else h.T("devices.last_seen", ("when", Html.MomentText(d.LastSeen)));
            if (d.Ip is not null) { h.Text(" · "); h.Text(d.Ip); }
            h.Text(" · ");
            h.T("devices.since", ("date", Html.MomentText(d.CreatedAt)));
        }
    }

    public void Write(ref Html h)
    {
        IComponent end = d.Current ? new Badge("devices.this", "accent") : new LinkButton($"/account/devices/{d.Id}/end", "devices.end", ButtonKind.QuietDanger);
        new ListRow(new Lead(DeviceName.Of(d.UserAgent).Icon), new DeviceLabel(d.UserAgent), new Sub(d), end).Write(ref h);
    }
}
