using Base.Accounts;
using Base.Core;
using Base.Data;
using Base.Service;
using Base.Web.Settings;

namespace Base.Web.Notifications;

/// <summary>The quiet hours of the caller as the settings card shows them, and what waits for the end of the window: how many unread notices, and when they come as one summary (<c>HH:MM</c> in the person's zone; null while none waits).</summary>
public sealed record QuietHoursView(QuietSettings Settings, int Waiting, string? WaitingUntil);

/// <summary>The quiet hours of the caller and what waits (decision 783). Only the caller's own, by the statements themselves (DATA-03). Any signed-in person.</summary>
[NoTool("the quiet hours are the person's own settings page")]
public sealed class ReadQuietHours(Zones zones) : Service<None, QuietHoursView>
{
    public override ServiceInfo Info => new(Op.Read, Permissions.Session);

    protected override async ValueTask<Result<QuietHoursView>> Run(Call<None> c)
    {
        var batch = c.Sql.Batch();
        var stored = batch.Add(QuietHoursReader.Sql, static r => (r.GetString(0), r.GetString(1)), c.UserId, QuietHoursReader.Keys);
        var waiting = batch.Add(NotificationStore.WaitingSql, NotificationStore.ReadWaiting, c.UserId);
        await batch.RunAsync(c.Ct);
        var settings = QuietSettings.Of(stored.Items.ToDictionary(x => x.Item1, x => x.Item2));
        var w = waiting.Items[0];
        var until = w.Count > 0 && w.Until is { } at ? QuietHours.Clock(Minutes(TimeZoneInfo.ConvertTime(at, zones.For(c.Caller)))) : null;
        return new QuietHoursView(settings, w.Count, until);
    }

    private static int Minutes(DateTimeOffset local) => local.Hour * 60 + local.Minute;
}

/// <summary>What the form sends: the switch, the two times as typed and the weekdays (1 Monday to 7 Sunday).</summary>
public sealed record SaveQuietHoursInput(bool On, string From, string To, IReadOnlyList<int> Days);

/// <summary>
/// Saves the caller's quiet hours as their own settings (decision 783). Every wrong field is named at once (FORM-02): a time that is not <c>HH:MM</c> in 24 hours, a start that equals the end, a day outside Monday to Sunday, no day at all while the hours are on.
/// The values are stored in one statement for the caller only (DATA-03). Switching the hours OFF lets what waits come at once (the next pass of the summary worker): the person asked for no more waiting.
/// </summary>
[NoTool("the quiet hours are the person's own settings page")]
public sealed class SaveQuietHours(TimeProvider time) : Service<SaveQuietHoursInput, None>
{
    public override ServiceInfo Info => new(Op.Write, Permissions.Session);

    protected override Error? Validate(SaveQuietHoursInput i)
    {
        var v = new Validator();
        var from = QuietHours.TryParseClock(i.From?.Trim(), out var f);
        var to = QuietHours.TryParseClock(i.To?.Trim(), out var t);
        if (!from) v.Fail(QuietHours.FromKey, "clock");
        if (!to) v.Fail(QuietHours.ToKey, "clock");
        if (i.On && from && to && f == t) v.Fail(QuietHours.ToKey, "same_time");
        if (i.Days.Any(d => d is < 1 or > 7)) v.Fail(QuietHours.DaysKey, Validator.NotValid);
        else if (i.On && i.Days.Count == 0) v.Fail(QuietHours.DaysKey, "no_day");
        return v.Error;
    }

    protected override async ValueTask<Result<None>> Run(Call<SaveQuietHoursInput> c)
    {
        QuietHours.TryParseClock(c.In.From.Trim(), out var from);
        QuietHours.TryParseClock(c.In.To.Trim(), out var to);
        var days = c.In.Days.Distinct().Order().Select(d => d.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        string[] keys = [QuietHours.OnKey, QuietHours.FromKey, QuietHours.ToKey, QuietHours.DaysKey];
        string[] values = [System.Text.Json.JsonSerializer.Serialize(c.In.On), System.Text.Json.JsonSerializer.Serialize(QuietHours.Clock(from)), System.Text.Json.JsonSerializer.Serialize(QuietHours.Clock(to)), System.Text.Json.JsonSerializer.Serialize(days)];
        await c.Tx.ExecAsync(SettingsStore.UpsertManySql, c.Ct, c.UserId, keys, values);
        if (!c.In.On) await c.Tx.ExecAsync("update notifications set held_until = $2 where user_id = $1 and held_until > $2", c.Ct, c.UserId, time.GetUtcNow());
        return new None();
    }
}
