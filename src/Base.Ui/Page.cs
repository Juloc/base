using Base.Core;
using Base.Service;

namespace Base.Ui;

/// <summary>
/// The route and the permission of a page. A page without a permission cannot be made: the guard of every page is in this attribute (SEC-03).
/// A page that needs no session says so with <see cref="Public"/> in the place of the permission, so it can never be public by forgetting.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class PageAttribute : Attribute
{
    /// <summary>In the place of the permission: this page is open to everybody, signed in or not (the sign-in page, an about page).</summary>
    public const string Public = "*";

    public string Route { get; }
    public string Permission { get; }
    public bool IsPublic => Permission == Public;

    /// <summary>The largest body of a post to this page. A form is small; the door's pages take 4 KiB, as the 0.x door did.</summary>
    public int MaxBody { get; init; } = DefaultMaxBody;

    public const int DefaultMaxBody = 64 * 1024;

    /// <summary>The page takes a post and shows nothing at a get (a sign-out button has no page of its own): a get answers 405.</summary>
    public bool PostOnly { get; init; }

    public PageAttribute(string route, string permission)
    {
        if (string.IsNullOrWhiteSpace(route) || route[0] != '/') throw new ArgumentException("A page route starts with a slash.", nameof(route));
        if (string.IsNullOrWhiteSpace(permission)) throw new ArgumentException("A page names its permission.", nameof(permission));
        Route = route;
        Permission = permission;
    }
}

/// <summary>What a page may ask for. A page over a budget logs one warning; the tests fail it. Declare more only with a reason.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class BudgetAttribute : Attribute
{
    public int Calls { get; init; } = 3;
    public int Trips { get; init; } = 3;
    public int Kb { get; init; } = 100;
}

/// <summary>
/// A page loads, then renders: <see cref="Load"/> fetches all data (it may await), <see cref="Define"/> builds the frame and awaits nothing and
/// touches no data. A new instance is made for every request, so a page keeps what it loaded in its fields. Pages call services, never SQL.
/// </summary>
public abstract class Page
{
    public abstract ValueTask Load(PageContext c);

    public abstract void Define(PageBody page);

    /// <summary>
    /// What a page does with a form posted to it, after the guard has let it through (a session, the permission, the origin and the form token, SEC-04).
    /// A page that overrides it takes POST at its route; one that does not answers 405. Call services through <c>c.Run</c>, then answer with
    /// <see cref="PageResult.Redirect"/> or, when the input was wrong, <see cref="PageResult.From"/> the error.
    /// </summary>
    public virtual ValueTask<PageResult> Post(PageContext c, FormData form) => ValueTask.FromResult(PageResult.Fail(Error.Invalid("invalid", "This page takes no form.")));

    /// <summary>The entered values and the errors of a failed post, while <see cref="Define"/> runs (empty on a first visit). Give it to the fields.</summary>
    protected FormState Form { get; private set; } = FormState.Empty;

    internal void SetForm(FormState state) => Form = state;
}

/// <summary>What a page knows of its request.</summary>
public sealed class PageContext
{
    private readonly RequestScope _scope;
    private readonly Microsoft.AspNetCore.Http.HttpRequest _request;

    internal PageContext(RequestScope scope, Caller? caller, Microsoft.AspNetCore.Http.HttpRequest request, CancellationToken ct)
    {
        _scope = scope;
        Caller = caller;
        _request = request;
        Ct = ct;
    }

    /// <summary>Who asks. Null only on a public page that someone opens without a session.</summary>
    public Caller? Caller { get; }

    public CancellationToken Ct { get; }

    /// <summary>Whether the caller has this permission (in memory). A page uses it to show or hide what only some people may do; the service still checks.</summary>
    public bool Allows(string permission) => _scope.Allows(permission);

    /// <summary>Set by <see cref="Fail"/>: the answer is then this error and nothing is rendered.</summary>
    public Error? Error { get; private set; }

    public string? Query(string name) => _request.Query.TryGetValue(name, out var v) ? v.ToString() : null;

    public ValueTask<Result<TOut>> Run<TIn, TOut>(Service<TIn, TOut> service, TIn input) => _scope.Run(service, input, Ct);

    /// <summary>Gives up: the request ends with this error (a status and a short text).</summary>
    public void Fail(Error error) => Error = error;

    /// <summary>Set by <see cref="Redirect"/>: the answer is then a 303 to this path and nothing is rendered.</summary>
    public string? RedirectTo { get; private set; }

    /// <summary>
    /// Does not show this page: the person goes to another page of this server (a signed-in person at the sign-in page, a setup that is over). Only a path of this server;
    /// anything else is a mistake of the code, as in <see cref="PageResult.Redirect"/>.
    /// </summary>
    public void Redirect(string to) =>
        RedirectTo = RequestChecks.IsLocalPath(to) ? to : throw new ArgumentException("A redirect goes to a path of this server.", nameof(to));
}

/// <summary>The page being built: its title (a text key) and the parts of its body.</summary>
public sealed class PageBody
{
    internal readonly List<IComponent> Children = [];
    internal string? TitleKey { get; private set; }

    /// <summary>The frame of the door: the page is one card in the middle of an empty page (<c>main.auth</c>), as sign-in and setup have always looked.</summary>
    internal bool IsDoor { get; private set; }

    public PageBody Door()
    {
        IsDoor = true;
        return this;
    }

    public PageBody Title(string key)
    {
        TitleKey = key;
        return this;
    }

    public PageBody Add(IComponent component)
    {
        Children.Add(component);
        return this;
    }
}
