using System.Text.Json;
using System.Text.Json.Nodes;
using Base.Core;
using Base.Service;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Web;

/// <summary>The declared sets with their services, resolved and checked once at start.</summary>
internal sealed class OfflineRegistry
{
    private readonly Dictionary<string, OfflineEntry> _byName;

    private OfflineRegistry(IReadOnlyList<OfflineEntry> sets) => (Sets, _byName) = (sets, sets.ToDictionary(s => s.Set.Name, StringComparer.Ordinal));

    public IReadOnlyList<OfflineEntry> Sets { get; }

    public OfflineEntry? Find(string name) => _byName.GetValueOrDefault(name);

    public static OfflineRegistry Build(IServiceProvider services, IReadOnlyList<OfflineSet> sets)
    {
        var entries = new List<OfflineEntry>();
        foreach (var set in sets)
        {
            var read = Resolve(services, set, set.Read, "the read service", action: false);
            if (read is not Service<None, IReadOnlyList<OfflineRow>> rows)
                throw new InvalidOperationException($"The offline set '{set.Name}': {set.Read.Name} is not a Service<None, IReadOnlyList<OfflineRow>>.");
            var actions = new Dictionary<string, IOfflineRunner>(StringComparer.Ordinal);
            foreach (var action in set.Actions)
            {
                var service = Resolve(services, set, action.Service, $"the action '{action.Name}'", action: true);
                var types = ServiceEndpoints.ServiceTypes(action.Service)!.Value;
                if (!types.In.IsGenericType || types.In.GetGenericTypeDefinition() != typeof(OfflineInput<>) || types.Out != typeof(OfflineAnswer))
                    throw new InvalidOperationException($"The offline set '{set.Name}': {action.Service.Name} is not a Service<OfflineInput<T>, OfflineAnswer>.");
                actions.Add(action.Name, (IOfflineRunner)Activator.CreateInstance(typeof(OfflineRunner<>).MakeGenericType(types.In.GetGenericArguments()[0]), service)!);
            }
            entries.Add(new OfflineEntry(set, rows, actions));
        }
        return new OfflineRegistry(entries);
    }

    private static IService Resolve(IServiceProvider services, OfflineSet set, Type type, string what, bool action)
    {
        if (services.GetService(type) is not IService service || ServiceEndpoints.ServiceTypes(type) is null)
            throw new InvalidOperationException($"The offline set '{set.Name}': {what} {type.Name} is not a registered service of the app.");
        if (OfflineRules.Refusal(type, service.Info, action) is { } why)
            throw new InvalidOperationException($"The offline set '{set.Name}': {type.Name} may not be {what}: {why}.");
        return service;
    }
}

internal sealed record OfflineEntry(OfflineSet Set, Service<None, IReadOnlyList<OfflineRow>> Read, IReadOnlyDictionary<string, IOfflineRunner> Actions);

/// <summary>Runs one action of one input type through the normal service path.</summary>
internal interface IOfflineRunner
{
    /// <summary>The input of the action from its JSON, or false when it does not fit.</summary>
    bool TryInput(JsonObject? input, out object? value);

    ValueTask<Result<OfflineAnswer>> Run(RequestScope scope, OfflineCall call, object input, CancellationToken ct);
}

internal sealed class OfflineRunner<T>(Service<OfflineInput<T>, OfflineAnswer> service) : IOfflineRunner
{
    public bool TryInput(JsonObject? input, out object? value)
    {
        value = null;
        try { value = (input ?? []).Deserialize<T>(ServiceEndpoints.Json); }
        catch (Exception e) when (e is JsonException or NotSupportedException or ArgumentException or InvalidOperationException) { return false; }
        return value is not null;
    }

    public ValueTask<Result<OfflineAnswer>> Run(RequestScope scope, OfflineCall call, object input, CancellationToken ct) =>
        scope.Run(service, new OfflineInput<T>(call, (T)input), ct);
}
