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

/// <summary>
/// Everything a service gets for one call. The scope travels as a parameter, not in a static, so the data flow can be read.
/// A read service gets <see cref="Sql"/> (reads only, on the request's read connection); a write service gets <see cref="Tx"/> (its own transaction)
/// and reads through it too. The other handle is not there: asking for it throws, so a read service never holds a way to write.
/// </summary>
public readonly struct Call<TIn>
{
    private readonly SqlScope? _sql;
    private readonly SqlTx? _tx;

    public Call(TIn input, Caller caller, SqlScope sql, CancellationToken ct)
    {
        In = input;
        Caller = caller;
        _sql = sql;
        _tx = null;
        Ct = ct;
    }

    public Call(TIn input, Caller caller, SqlTx tx, CancellationToken ct)
    {
        In = input;
        Caller = caller;
        _sql = null;
        _tx = tx;
        Ct = ct;
    }

    public TIn In { get; }
    public Caller Caller { get; }
    public Guid UserId => Caller.UserId;
    public CancellationToken Ct { get; }

    /// <summary>The read connection of the request. Only a read service has it.</summary>
    public SqlScope Sql => _sql ?? throw new InvalidOperationException("A write service reads and writes through c.Tx.");

    /// <summary>The transaction of this call. Only a write service has it.</summary>
    public SqlTx Tx => _tx ?? throw new InvalidOperationException("A read service has no transaction: it cannot write.");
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

    /// <summary>
    /// Checks the input before anything is asked of the database (the third step of the framework's order): null when it is fine, else the error that
    /// names each wrong field (<see cref="Validator"/>). An invalid input costs no connection and no transaction.
    /// </summary>
    protected virtual Error? Validate(TIn input) => null;

    internal Error? Check(TIn input) => Validate(input);

    internal ValueTask<Result<TOut>> Execute(Call<TIn> c) => Run(c);
}
