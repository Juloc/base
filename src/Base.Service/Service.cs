using Base.Core;
using Base.Data;

namespace Base.Service;

/// <summary>
/// What a service does with the database. <see cref="Read"/>: statements on the request's read connection. <see cref="Write"/>: one transaction of its own.
/// <see cref="Execute"/>: the framework opens no transaction and gives no SQL handle; the logic underneath owns its statements and connections. It exists for what must
/// not sit inside an open transaction or hold a connection of the request: a password hash (about 200 ms and 64 MiB), a call to another server. Such a service is exempt
/// from the trip budgets (PERF-01, PERF-02: the scope cannot count what it does not see) and says why in a comment.
/// </summary>
public enum Op { Read, Write, Execute }

/// <summary>
/// Who may call a service. <see cref="Public"/>: nobody needs a session; the service has no permission and gets no caller. <see cref="User"/>: a session and the permission.
/// <see cref="Admin"/>: the same check as User; kept apart so a reader of the code sees which services only administrators run (the permission still decides).
/// </summary>
public enum Area { Public, User, Admin }

/// <summary>
/// What a service is: a read, a write or an execute, who may call it, and the permission it needs. A service of the area User or Admin without a permission
/// cannot be made, so it stops the start; a Public one has none.
/// </summary>
public readonly record struct ServiceInfo
{
    public Op Op { get; }
    public Area Area { get; }
    public string Permission { get; }

    /// <summary>
    /// The purpose of a dangerous step (<c>people.delete</c>, a short key of the app): the service then runs only while the session was confirmed in the last five minutes (AUTH-15, <see cref="StepUpRule"/>), else the
    /// call is refused with <c>stepup.needed</c> before anything is read or written, and a page sends the person to confirm and back. Null: no confirmation asked (the default).
    /// </summary>
    public string? StepUp { get; init; }

    public ServiceInfo(Op op, string permission, Area area = Area.User)
    {
        if (area == Area.Public) throw new ArgumentException("A public service has no permission: use ServiceInfo.Public.", nameof(area));
        if (string.IsNullOrWhiteSpace(permission)) throw new ArgumentException("A service names its permission.", nameof(permission));
        Op = op;
        Area = area;
        Permission = permission;
    }

    private ServiceInfo(Op op)
    {
        Op = op;
        Area = Area.Public;
        Permission = "";
    }

    /// <summary>A service that needs no session and no permission (the door: sign-in, setup). It gets no caller.</summary>
    public static ServiceInfo Public(Op op) => new(op);
}

/// <summary>
/// Where the request comes from: the key of the client address (for lockouts and the list of devices, the forwarded headers already applied through
/// <c>ProxyTrust</c>) and the user agent. Set once per request in the <see cref="RequestScope"/>, so the logic that limits and records sees what the 0.x endpoints gave it.
/// </summary>
public readonly record struct ClientInfo(string Address, string? UserAgent);

/// <summary>Reads <see cref="ClientInfo"/> from a request. The web host registers the one that uses the address key of the accounts; without one the plain remote address is used.</summary>
public interface IClientReader
{
    ClientInfo Read(Microsoft.AspNetCore.Http.HttpContext ctx);
}

/// <summary>The input of a service that needs none.</summary>
public readonly record struct None;

/// <summary>
/// Everything a service gets for one call. The scope travels as a parameter, not in a static, so the data flow can be read.
/// A read service gets <see cref="Sql"/> (reads only, on the request's read connection); a write service gets <see cref="Tx"/> (its own transaction)
/// and reads through it too. An execute service gets neither. The other handles are not there: asking for them throws, so a read service never holds a way to write.
/// A public service gets no caller: asking for it throws.
/// </summary>
public readonly struct Call<TIn>
{
    private readonly SqlScope? _sql;
    private readonly SqlTx? _tx;
    private readonly Caller? _caller;

    public Call(TIn input, Caller? caller, SqlScope sql, CancellationToken ct, ClientInfo client = default)
    {
        In = input;
        _caller = caller;
        _sql = sql;
        _tx = null;
        Ct = ct;
        Client = client;
    }

    public Call(TIn input, Caller? caller, SqlTx tx, CancellationToken ct, ClientInfo client = default)
    {
        In = input;
        _caller = caller;
        _sql = null;
        _tx = tx;
        Ct = ct;
        Client = client;
    }

    /// <summary>An execute service: no connection and no transaction of the framework.</summary>
    public Call(TIn input, Caller? caller, CancellationToken ct, ClientInfo client = default)
    {
        In = input;
        _caller = caller;
        _sql = null;
        _tx = null;
        Ct = ct;
        Client = client;
    }

    public TIn In { get; }

    /// <summary>Who asks. A public service has none (it throws): it must not depend on who happens to be signed in.</summary>
    public Caller Caller => _caller ?? throw new InvalidOperationException("A public service gets no caller.");
    public Guid UserId => Caller.UserId;
    public CancellationToken Ct { get; }

    /// <summary>The address key and user agent of the client.</summary>
    public ClientInfo Client { get; }

    /// <summary>The read connection of the request. Only a read service has it.</summary>
    public SqlScope Sql => _sql ?? throw new InvalidOperationException("Only a read service has c.Sql (a write service uses c.Tx, an execute service has neither).");

    /// <summary>The transaction of this call. Only a write service has it.</summary>
    public SqlTx Tx => _tx ?? throw new InvalidOperationException("Only a write service has c.Tx (a read service cannot write, an execute service has neither).");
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
