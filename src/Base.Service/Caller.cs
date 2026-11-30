using Base.Data;

namespace Base.Service;

/// <summary>Who asks: the person behind the session, with what the page frame needs (name, language). A person has exactly one role.</summary>
public sealed record Caller(Guid UserId, string Role, string Name, string Language);

/// <summary>
/// Finds the caller from the session token of the cookie. The one statement also brings what the page frame needs, so it is the first and
/// the only trip for the person. The real implementation comes with the accounts; the skeleton has a stub.
/// </summary>
public interface ICallerReader
{
    /// <summary>The caller, or null when there is no such session.</summary>
    ValueTask<Caller?> ReadAsync(SqlScope sql, string sessionToken, CancellationToken ct);
}

/// <summary>Where the session token travels. A stand-in until the guard of step 2 owns the cookie.</summary>
public static class SessionCookieName
{
    public const string Value = "session";
}
