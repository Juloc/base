using System.Text.RegularExpressions;
using Base.Core;
using Base.Service;

namespace Base.Web;

/// <summary>Whether a hub is set up, whether the person switched the AI on, and the calls of today against the limit: what the person's AI card shows. Any signed-in person, about themselves (the id is the caller's, never an input, DATA-03).</summary>
public sealed class ReadAiState(HubAi ai) : Service<None, AiState>
{
    public override ServiceInfo Info => new(Op.Execute, Permissions.Session);

    protected override async ValueTask<Result<AiState>> Run(Call<None> c) => await ai.StateAsync(c.UserId, c.Ct);
}

/// <summary>What an app asks the AI: a short fixed <see cref="Purpose"/> key (the log says only this), the prompt of the app and its context, and how many tokens the answer may have.</summary>
public sealed record AskInput(string Purpose, string System, string Text, int MaxTokens = HubAi.DefaultMaxTokens);

/// <summary>
/// The AI through the hub for an app's page (AI-01): the app builds the prompt and the context, this does the rest in the order of 0.x (<c>HubAi</c>, unchanged): the person's switch and a connected hub (else <c>ai_off</c>), the call counted BEFORE it is made against
/// the person's daily limit and the daily cap (else <c>ai_limit</c>, nothing goes to the hub), the call with the app key and a time limit, and the hub's error as one of <c>ai_used_up</c> (with its reset time), <c>ai_unavailable</c> or <c>ai_failed</c>. The answer is
/// text, never kept. It asks for no permission but a session, since the page that calls it names its own; the person's switch is the gate. Execute: it calls another server, which is exempt from the 30 ms of a page (PERF-01) and has no statement of the request to
/// count (the counting of calls is the logic's own). Never a question, an answer or the key in a log.
/// </summary>
public sealed partial class AskAi(HubAi ai) : Service<AskInput, string>
{
    [GeneratedRegex("^[a-z][a-z0-9._-]{0,39}$")]
    private static partial Regex PurposePattern();

    public override ServiceInfo Info => new(Op.Execute, Permissions.Session);

    protected override Error? Validate(AskInput input) =>
        PurposePattern().IsMatch(input.Purpose ?? "") ? null : Error.Invalid("invalid", "The purpose is a short key: a-z, digits, dot, dash, underscore.");

    protected override async ValueTask<Result<string>> Run(Call<AskInput> c) =>
        await ai.AskAsync(c.UserId, c.In.Purpose, c.In.System, c.In.Text, c.Ct, c.In.MaxTokens);
}
