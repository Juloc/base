using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Base.Core;
using Base.Service;
using Base.Ui;
using Microsoft.Extensions.Logging;

namespace Base.Web;

/// <summary>One action as the device sends it.</summary>
internal sealed record OfflineEnvelope(Guid Id, string? Name, string? At, string? Row, string? Version, string? Mark, JsonObject? Input);

/// <summary>What is answered to one action: <c>done</c>, <c>already</c> or <c>dropped</c>, with the reason in the person's language.</summary>
internal sealed record OfflineReply(Guid Id, string State, string? Why);

/// <summary>
/// The offline sets of the app for one request (decision 908). A page of a set reads with <see cref="LoadAsync"/> and takes its forms with <see cref="PostAsync"/>; the two JSON addresses of a set use the same engine, so an action
/// sent later runs exactly like one pressed now: through the service, with the rights of the person now.
/// </summary>
public sealed class OfflineSets
{
    private const int MostInput = 1024, MostRowId = 200, MostVersion = 100, MostMark = 200;

    /// <summary>The most offline actions of one person in a minute, the refused ones too; past it the device waits and sends the rest later.</summary>
    internal const int ActionsPerMinute = 300;
    private static readonly TimeSpan Oldest = TimeSpan.FromDays(7), Ahead = TimeSpan.FromMinutes(2);
    private static readonly Error Repeat = Error.Conflict("offline.repeat", "This action ran already.");

    private readonly RequestScope _scope;
    private readonly OfflineRegistry _registry;
    private readonly OfflineStore _store;
    private readonly TextCatalog _texts;
    private readonly TimeProvider _clock;
    private readonly RateLimit _limit;
    private readonly ILogger _log;

    internal OfflineSets(RequestScope scope, OfflineRegistry registry, OfflineStore store, TextCatalog texts, TimeProvider clock, RateLimit limit, ILogger log) =>
        (_scope, _registry, _store, _texts, _clock, _limit, _log) = (scope, registry, store, texts, clock, limit, log);

    /// <summary>The rows of a set for its page. A refusal of the read service fails the page as any other.</summary>
    public async ValueTask<OfflineView> LoadAsync(PageContext c, string set)
    {
        if (_registry.Find(set) is not { } entry) { c.Fail(Error.NotFound()); return new OfflineView(set, "/", []); }
        var rows = await RowsAsync(entry, c.Ct);
        if (!rows.Ok) c.Fail(rows.Error!);
        return new OfflineView(entry.Set.Name, entry.Set.Page, rows.Ok ? rows.Value : [], entry.Set.View);
    }

    /// <summary>
    /// A form of the list posted by the browser itself (without script): the action <c>act</c> on the row <c>row</c> with its <c>version</c> and <c>mark</c>, the other fields as its input (<c>done</c> is a yes or no). Back to the page.
    /// </summary>
    public async ValueTask<PageResult> PostAsync(PageContext c, FormData form, string set)
    {
        if (_registry.Find(set) is not { } entry) return PageResult.Fail(Error.NotFound());
        var rows = await RowsAsync(entry, c.Ct);
        if (!rows.Ok) return PageResult.From(rows.Error!);
        var input = new JsonObject();
        foreach (var name in form.Names)
        {
            if (name is "act" or "row" or "version" or "mark" or RequestChecks.TokenField) continue;
            var value = form.Get(name);
            input[name] = name == "done" ? JsonValue.Create(value == "true") : JsonValue.Create(value);
        }
        var row = form.Get("row");
        var envelope = new OfflineEnvelope(Ids.New(), form.Get("act"), null, row.Length > 0 ? row : null, form.Get("version"), form.Get("mark") is { Length: > 0 } mark ? mark : null, input);
        var (replies, stop) = await ApplyAsync(entry, Guid.Empty, [envelope], rows.Value, null, c.Ct);
        if (stop is not null) return PageResult.From(stop);
        return replies is [{ State: "dropped" }] ? PageResult.Redirect(entry.Set.Page, "offline.hint_dropped") : PageResult.Redirect(entry.Set.Page);
    }

    /// <summary>The rows the read service answers, within the limits of the set: too many are cut, a row that is too large or has no id of its own is left out.</summary>
    internal async ValueTask<Result<List<OfflineRow>>> RowsAsync(OfflineEntry entry, CancellationToken ct)
    {
        var result = await _scope.Run(entry.Read, default, ct);
        if (!result.Ok) return result.Error!;
        var set = entry.Set;
        var rows = new List<OfflineRow>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var left = 0;
        foreach (var given in result.Value)
        {
            if (rows.Count == set.MaxRows) { left += 1; continue; }
            var row = given;
            if (row.Fields is { Count: > 0 } fields) row = row with { Fields = fields.Where(f => set.Fields.Contains(f.Key)).ToDictionary(StringComparer.Ordinal) };
            if (row.Id is not { Length: > 0 and <= MostRowId } || !ids.Add(row.Id) || row.Version.Length > MostVersion || row.Mark?.Length > MostMark
                || BytesOf(JsonSerializer.SerializeToElement(row, ServiceEndpoints.Json)) > set.RowBytes) { left++; continue; }
            rows.Add(row);
        }
        if (left > 0) _log.LogWarning("Offline set {Set}: {Count} rows are not shown (more than {Most} rows, a row over {Bytes} bytes, or an id or version that does not fit).", set.Name, left, set.MaxRows, set.RowBytes);
        return rows;
    }

    /// <summary>
    /// The bytes of a JSON value as the device counts them: the UTF-8 of what <c>JSON.stringify</c> writes, where only the quote, the backslash and control characters are escaped. .NET's encoders write letters that are not ASCII
    /// (the default one) or above U+FFFF (the relaxed one) as <c>\uXXXX</c>, so their length is another.
    /// </summary>
    private static int BytesOf(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => 1 + Math.Max(1, value.EnumerateObject().Sum(p => BytesOf(p.Name) + BytesOf(p.Value) + 2)),
        JsonValueKind.Array => 1 + Math.Max(1, value.EnumerateArray().Sum(v => BytesOf(v) + 1)),
        JsonValueKind.String => BytesOf(value.GetString()!),
        _ => value.GetRawText().Length,
    };

    private static int BytesOf(string text)
    {
        var bytes = 2;
        foreach (var rune in text.EnumerateRunes())
            bytes += rune.Value switch { '"' or '\\' or '\b' or '\t' or '\n' or '\f' or '\r' => 2, < 0x20 => 6, _ => rune.Utf8SequenceLength };
        return bytes;
    }

    /// <summary>The bytes of the input of an action, null when a text in it is no text (half a surrogate pair).</summary>
    private static int? InputBytes(JsonObject input)
    {
        try { return BytesOf(JsonSerializer.SerializeToElement(input, ServiceEndpoints.Json)); }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or JsonException) { return null; }
    }

    /// <summary>The moment of an action: the device's, unless it is older than 7 days or ahead of now (a little ahead is a clock that runs fast and counts as now); then the arrival, and the app is told.</summary>
    internal static (DateTimeOffset At, bool Replaced) TimeOf(string? said, DateTimeOffset now)
    {
        if (said is null) return (now, false);          // a form posted now
        if (!DateTimeOffset.TryParse(said, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) || at < now - Oldest || at > now + Ahead) return (now, true);
        return (at > now ? now : at.ToUniversalTime(), false);
    }

    /// <summary>
    /// Runs the actions in the order given, one transaction each. An action whose number ran before is answered as it was the first time. A failure that may pass (no session, too many, a fault) stops the batch, so what is left is
    /// sent again; any other refusal drops that one action and the person is told.
    /// </summary>
    internal async ValueTask<(List<OfflineReply> Replies, Error? Stop)> ApplyAsync(OfflineEntry entry, Guid device, IReadOnlyList<OfflineEnvelope> actions, List<OfflineRow> rows, string? acceptLanguage, CancellationToken ct)
    {
        var caller = _scope.Caller!;
        var set = entry.Set.Name;
        var words = _texts.For(caller.Language, acceptLanguage);
        var replies = new List<OfflineReply>(actions.Count);
        foreach (var a in actions)
        {
            // every action counts, one that is refused or ran before too; what is past the limit is not looked at and stays on the device
            if (!_limit.Allow("offline", caller.UserId.ToString("N"), ActionsPerMinute, out var wait)) return (replies, Error.TooMany(wait));
            if (a.Id == Guid.Empty) { replies.Add(new(a.Id, "dropped", Why(words, "invalid"))); continue; }
            if (await _store.FindAsync(caller.UserId, a.Id, ct) is { } before) { replies.Add(new(a.Id, before.State, Why(words, before.Code))); continue; }

            IOfflineRunner? runner = null;
            object? input = null;
            var code = a.Name is null || !entry.Actions.TryGetValue(a.Name, out runner) || a.Row?.Length > MostRowId || a.Version?.Length > MostVersion || a.Mark?.Length > MostMark ? "invalid"
                : a.Input is not null && InputBytes(a.Input) is not <= MostInput and var size ? size is null ? "invalid" : "too_large"
                : !runner.TryInput(a.Input, out input) ? "invalid" : null;
            if (code is not null) { replies.Add(await DropAsync(caller.UserId, a.Id, set, device, code, words, ct)); continue; }

            var row = a.Row is null ? null : rows.Find(r => r.Id == a.Row);
            var declared = a.Row is null ? "" : a.Version ?? "";
            var matches = a.Row is null || (row is not null && (row.Version == declared || (device != Guid.Empty && await _store.OwnChangeAsync(caller.UserId, device, set, a.Row, declared, row.Version, ct))));
            var (at, replaced) = TimeOf(a.At, _clock.GetUtcNow());
            var id = a.Id;
            _scope.NextWrite = new WriteHooks(
                After: async (tx, who, output, t) => { var answer = (OfflineAnswer)output!; await _store.AnsweredAsync(tx, who.UserId, id, Word(answer.State), answer.Code, t); },
                Before: async (tx, who, t) => await _store.ClaimAsync(tx, who.UserId, id, set, device, t) ? null : Repeat);
            var result = await runner!.Run(_scope, new OfflineCall(id, at, replaced, a.Row, a.Mark, matches, row?.Version), input!, ct);

            if (result.Ok)
            {
                replies.Add(new(id, Word(result.Value.State), Why(words, result.Value.Code)));
                if (result.Value.State != OfflineState.Done) continue;
                var again = await RowsAsync(entry, ct);
                if (!again.Ok) return (replies, again.Error);
                rows = again.Value;
                // what this action made of the row it saw: the device's next action on the same version is then not "somebody else changed it". An add made the row whose id is the action's.
                var of = a.Row ?? id.ToString("D");
                if (device != Guid.Empty && matches && rows.Find(r => r.Id == of) is { } now) await _store.ResultAsync(caller.UserId, id, of, declared, now.Version, ct);
            }
            else if (result.Error == Repeat)
            {
                // the same number arrived a second time while the first still ran: its answer is there now
                if (await _store.FindAsync(caller.UserId, id, ct) is not { } first) return (replies, Error.TooMany(5));
                replies.Add(new(id, first.State, Why(words, first.Code)));
            }
            else if (result.Error!.Kind is ErrorKind.Unauthorized or ErrorKind.TooMany or ErrorKind.Failed or ErrorKind.BadGateway or ErrorKind.Unavailable or ErrorKind.GatewayTimeout)
                return (replies, result.Error);
            else
                replies.Add(await DropAsync(caller.UserId, id, set, device, result.Error.Kind switch { ErrorKind.Forbidden => "denied", ErrorKind.NotFound => "gone", ErrorKind.Invalid => "invalid", ErrorKind.TooLarge => "too_large", _ => "other" }, words, ct));
        }
        return (replies, null);
    }

    private async ValueTask<OfflineReply> DropAsync(Guid user, Guid id, string set, Guid device, string code, TextSet words, CancellationToken ct)
    {
        await _store.DroppedAsync(user, id, set, device, code, ct);
        return new OfflineReply(id, "dropped", Why(words, code));
    }

    private static string Word(OfflineState state) => state switch { OfflineState.Done => "done", OfflineState.Already => "already", _ => "dropped" };

    private static string? Why(TextSet words, string? code) =>
        code is null ? null : WebUtility.HtmlDecode(Encoding.UTF8.GetString(words.TryGet("offline.why." + code, out var own) ? own : words.Get("offline.why.other")));
}
