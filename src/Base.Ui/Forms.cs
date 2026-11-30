using Base.Core;
using Base.Service;
using Microsoft.AspNetCore.Http;

namespace Base.Ui;

/// <summary>The fields of a posted form, by name. A name that was not sent is an empty text, so a page never meets a null.</summary>
public sealed class FormData(IFormCollection form)
{
    public static readonly FormData Empty = new(FormCollection.Empty);

    public string Get(string name) => form.TryGetValue(name, out var v) ? v.ToString() : "";
}

/// <summary>
/// What a form shows when the server answers it again (FORM-02): the values the person entered, kept, and for each wrong field a short code, written in
/// words at the field. Without a failed post it is empty: the fields show their own starting values.
/// </summary>
public sealed class FormState
{
    public static readonly FormState Empty = new(null, null);

    private readonly FormData? _entered;
    private readonly IReadOnlyDictionary<string, string>? _errors;

    internal FormState(FormData? entered, IReadOnlyDictionary<string, string>? errors)
    {
        _entered = entered;
        _errors = errors;
    }

    /// <summary>Whether the person's own entries are shown (an answer to a failed post).</summary>
    public bool Entered => _entered is not null;

    /// <summary>The value to show in a field: what was entered, else the starting value.</summary>
    public string Value(string name, string start = "") => _entered is { } e ? e.Get(name) : start;

    /// <summary>The code of the problem of a field (<c>required</c>, <c>too_long</c>, ...), or null.</summary>
    public string? Error(string name) => _errors is not null && _errors.TryGetValue(name, out var code) ? code : null;
}

/// <summary>What a page answers to a post: go to another page, show the form again with its errors, or fail.</summary>
public sealed class PageResult
{
    internal enum Kind { Redirect, ShowAgain, Fail }

    internal Kind Which { get; }
    internal string? To { get; }
    internal string? Hint { get; }
    internal Error? Error { get; }

    private PageResult(Kind which, string? to = null, string? hint = null, Error? error = null)
    {
        Which = which;
        To = to;
        Hint = hint;
        Error = error;
    }

    /// <summary>
    /// 303 to a page of this server, with an optional hint: the key of a text, shown once by the next page ("Saved"). An address that is not a local
    /// path is a mistake of the code (it would be an open redirect) and throws.
    /// </summary>
    public static PageResult Redirect(string to, string? hintKey = null) =>
        RequestChecks.IsLocalPath(to) ? new(Kind.Redirect, to, hintKey) : throw new ArgumentException("A redirect goes to a path of this server.", nameof(to));

    /// <summary>The page is rendered again with what was entered and each error at its field; the status is 422. The error must name its fields.</summary>
    public static PageResult ShowAgain(Error error) =>
        error.Fields is { Count: > 0 } ? new(Kind.ShowAgain, error: error) : throw new ArgumentException("Showing a form again needs an error with fields.", nameof(error));

    /// <summary>The request ends with this error (a status and a short text).</summary>
    public static PageResult Fail(Error error) => new(Kind.Fail, error: error);

    /// <summary>The usual answer to the error of a service: wrong fields show the form again, anything else fails.</summary>
    public static PageResult From(Error error) => error.Fields is { Count: > 0 } ? ShowAgain(error) : Fail(error);
}
