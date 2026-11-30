using Base.Core;
using Base.Service;

namespace Base.Ui;

/// <summary>The route and the permission of a page. A page without a permission cannot be made: the guard of every page is in this attribute.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class PageAttribute : Attribute
{
    public string Route { get; }
    public string Permission { get; }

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
}

/// <summary>What a page knows of its request.</summary>
public sealed class PageContext
{
    private readonly RequestScope _scope;
    private readonly Microsoft.AspNetCore.Http.HttpRequest _request;

    internal PageContext(RequestScope scope, Caller caller, Microsoft.AspNetCore.Http.HttpRequest request, CancellationToken ct)
    {
        _scope = scope;
        Caller = caller;
        _request = request;
        Ct = ct;
    }

    public Caller Caller { get; }
    public CancellationToken Ct { get; }

    /// <summary>Set by <see cref="Fail"/>: the answer is then this error and nothing is rendered.</summary>
    public Error? Error { get; private set; }

    public string? Query(string name) => _request.Query.TryGetValue(name, out var v) ? v.ToString() : null;

    public ValueTask<Result<TOut>> Run<TIn, TOut>(Service<TIn, TOut> service, TIn input) => _scope.Run(service, input, Ct);

    /// <summary>Gives up: the request ends with this error (a status and a short text).</summary>
    public void Fail(Error error) => Error = error;
}

/// <summary>The page being built: its title (a text key) and the parts of its body.</summary>
public sealed class PageBody
{
    internal readonly List<IComponent> Children = [];
    internal string? TitleKey { get; private set; }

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
