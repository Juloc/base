using Base.Core;
using Base.Data;

namespace Base.Service;

public enum Op { Read, Write }

/// <summary>What a service is: a read or a write, and the permission it needs. A service without a permission cannot be made, so it stops the start.</summary>
public readonly record struct ServiceInfo
{
    public Op Op { get; }
    public string Permission { get; }

    public ServiceInfo(Op op, string permission)
    {
        if (string.IsNullOrWhiteSpace(permission)) throw new ArgumentException("A service names its permission.", nameof(permission));
        Op = op;
        Permission = permission;
    }
}

/// <summary>Everything a service gets for one call. The scope travels as a parameter, not in a static, so the data flow can be read.</summary>
public readonly struct Call<TIn>(TIn input, Caller caller, SqlScope sql, CancellationToken ct)
{
    public TIn In { get; } = input;
    public Caller Caller { get; } = caller;
    public Guid UserId => Caller.UserId;
    public SqlScope Sql { get; } = sql;
    public CancellationToken Ct { get; } = ct;
}

/// <summary>What the framework knows of a service without its types (the start checks every one).</summary>
public interface IService
{
    ServiceInfo Info { get; }
}

/// <summary>
/// The only door into the backend: one class, one operation. An expected failure is a <see cref="Result{T}"/>, never an exception (CODE-04).
/// A service is a singleton and keeps no state of a request. Call it through <see cref="RequestScope.Run{TIn, TOut}"/>, which checks the permission first.
/// </summary>
public abstract class Service<TIn, TOut> : IService
{
    public abstract ServiceInfo Info { get; }

    protected abstract ValueTask<Result<TOut>> Run(Call<TIn> c);

    internal ValueTask<Result<TOut>> Execute(Call<TIn> c) => Run(c);
}
