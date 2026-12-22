using System.Globalization;
using Base.Core;
using Base.Data;

namespace Base.Web;

/// <summary>
/// The AI inside an order (<see cref="HubAi.InOrder"/>), for a job handler of the app and nowhere else: a call can put the job off (<see cref="JobLaterException"/>, the handler lets it through). The person is the one who started the order.
/// </summary>
public sealed class AiOrderClient
{
    private readonly HubAi _ai;
    private readonly Guid _order;

    internal AiOrderClient(HubAi ai, Guid orderId) => (_ai, _order) = (ai, orderId);

    /// <summary>Asks the AI as <c>HubAi.AskAsync</c> does, counted in the order instead of the day, with up to <see cref="HubAi.OrderTimeout"/> for the answer.</summary>
    public Task<Result<string>> AskAsync(string purpose, string system, string text, IReadOnlyList<AiImage>? images = null, int maxTokens = HubAi.DefaultMaxTokens, CancellationToken ct = default) =>
        _ai.AskInOrderAsync(_order, purpose, system, text, images, maxTokens, ct);

    /// <summary>Orders a picture as <c>HubAi.DrawAsync</c> does, counted in the order instead of the day.</summary>
    public Task<Result<AiPicture>> DrawAsync(string purpose, string prompt, IReadOnlyList<AiImage>? references = null, CancellationToken ct = default) =>
        _ai.DrawInOrderAsync(_order, purpose, prompt, references, ct);
}

public sealed partial class HubAi
{
    /// <summary>How long one text call inside an order may take (a picture: <see cref="DrawTimeout"/>). Settable for tests only.</summary>
    public TimeSpan OrderTimeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The calls of an order (<see cref="AiOrders.StartAsync"/>), for a job handler. Each takes one of the order's calls before it is made and none of the day's. <c>ai_order_stopped</c> (stopped, finished, expired or unknown) and
    /// <c>ai_order_spent</c> send nothing. When the AI's budget is used up the call is given back and <see cref="JobLaterException"/> is thrown, at once for every further call until then; an AI that is away gives the call back and answers
    /// <c>ai_unavailable</c>; every other answer counts.
    /// </summary>
    public AiOrderClient InOrder(Guid orderId) => new(this, orderId);

    internal Task<Result<string>> AskInOrderAsync(Guid orderId, string purpose, string system, string text, IReadOnlyList<AiImage>? images, int maxTokens, CancellationToken ct)
    {
        CheckPurpose(purpose);
        return InOrderAsync(orderId, purpose, (user, count) =>
            CallAsync(user, purpose, system ?? "", text ?? "", Math.Clamp(maxTokens, 1, MaxTokens), ct, images is { Count: > 0 } ? images : null, count, OrderTimeout), ct);
    }

    internal Task<Result<AiPicture>> DrawInOrderAsync(Guid orderId, string purpose, string prompt, IReadOnlyList<AiImage>? references, CancellationToken ct)
    {
        CheckPurpose(purpose);
        return InOrderAsync(orderId, purpose, (user, count) => DrawCallAsync(user, purpose, prompt ?? "", references is { Count: > 0 } ? references : null, ct, count), ct);
    }

    private async Task<Result<T>> InOrderAsync<T>(Guid orderId, string purpose, Func<Guid, Count, Task<(Result<T> Result, string? HubCode)>> call, CancellationToken ct)
    {
        var order = await FindOrderAsync(orderId, ct);
        if (OrderRefusal(order) is { } refused)
        {
            LogCall(purpose, refused, null);
            return refused;
        }
        var taken = false;
        var (result, hubCode) = await call(order!.UserId, async token =>
        {
            taken = (await _db.ScalarAsync<int?>(AiOrderStore.TakeSql, token, orderId, _clock.GetUtcNow())) is not null;
            // not taken: stopped or put off meanwhile (another call), else all calls are used
            return taken ? null : OrderRefusal(await FindOrderAsync(orderId, token)) ?? AiCodes.OrderSpentError();
        });
        LogCall(purpose, result.Error, hubCode);
        if (!taken) return result;
        if (result.Error?.Code == AiCodes.UsedUp)
        {
            var now = _clock.GetUtcNow();
            var until = result.Error.Fields?.TryGetValue("resetsAt", out var at) == true && DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) && t > now ? t : now + TimeSpan.FromHours(1);
            await _db.ExecAsync(AiOrderStore.PostponeSql, CancellationToken.None, orderId, until);
            throw new JobLaterException(until);
        }
        if (result.Error?.Code == AiCodes.Unavailable) await _db.ExecAsync(AiOrderStore.GiveBackSql, CancellationToken.None, orderId);
        return result;
    }

    private sealed record OrderRow(Guid UserId, string State, DateTimeOffset? ResumeAt, DateTimeOffset ExpiresAt);

    private async Task<OrderRow?> FindOrderAsync(Guid orderId, CancellationToken ct) =>
        await _db.FirstAsync(AiOrderStore.FindSql, static r => new OrderRow(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : r.Time(2), r.Time(3)), ct, orderId);

    /// <summary>Why the order takes no call now: null when it does (as far as the state and the times say), an error when it is over, and the job is put off while its budget is used up.</summary>
    private Error? OrderRefusal(OrderRow? order)
    {
        var now = _clock.GetUtcNow();
        if (order is null || order.State != "running" || order.ExpiresAt <= now) return AiCodes.OrderStoppedError();
        if (order.ResumeAt is { } later && later > now) throw new JobLaterException(later);
        return null;
    }
}
