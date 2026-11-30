using Microsoft.Extensions.DependencyInjection;
using System.Reflection;
using Base.Data;

namespace Base.Service;

public static class ServiceRegistration
{
    /// <summary>
    /// Registers the framework (the request scope, the permission table) and, from the assemblies, every class derived from
    /// <see cref="Service{TIn, TOut}"/> as a singleton. The permission table is the app's role-to-permissions map.
    /// </summary>
    public static IServiceCollection AddServices<TCallerReader>(this IServiceCollection services, IReadOnlyDictionary<string, string[]> permissions, params Assembly[] assemblies)
        where TCallerReader : class, ICallerReader
    {
        services.AddSingleton(new Permissions(permissions));
        services.AddSingleton<ICallerReader, TCallerReader>();
        services.AddScoped<RequestScope>();
        foreach (var type in assemblies.SelectMany(a => a.GetTypes()).Where(IsService))
        {
            services.AddSingleton(type);
            services.AddSingleton(sp => (IService)sp.GetRequiredService(type));
        }
        return services;
    }

    private static bool IsService(Type t)
    {
        if (t.IsAbstract || t.IsInterface) return false;
        for (var b = t.BaseType; b is not null; b = b.BaseType)
            if (b.IsGenericType && b.GetGenericTypeDefinition() == typeof(Service<,>)) return true;
        return false;
    }

    /// <summary>
    /// Makes every service once, at start, so one that cannot name its permission stops the start and not the first request (the design of 1.0).
    /// </summary>
    public static void VerifyServices(this IServiceProvider services)
    {
        foreach (var s in services.GetServices<IService>()) _ = s.Info;
    }
}
