using System.Reflection;
using Billable.Common.Endpoints;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Billable.Common;

public static class ModuleExtensions
{
    /// <summary>Registers a module's handlers, endpoints and validators by scanning its assembly.</summary>
    public static IServiceCollection AddModuleFeatures(this IServiceCollection services, Assembly assembly)
    {
        var types = assembly.DefinedTypes
            .Where(t => t is { IsAbstract: false, IsInterface: false })
            .ToList();

        foreach (var handler in types.Where(t => t.IsAssignableTo(typeof(IHandler))))
        {
            services.TryAddScoped(handler);
        }

        foreach (var endpoint in types.Where(t => t.IsAssignableTo(typeof(IApiEndpoint))))
        {
            services.TryAddEnumerable(ServiceDescriptor.Transient(typeof(IApiEndpoint), endpoint));
        }

        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);

        return services;
    }

    public static IEndpointRouteBuilder MapApiEndpoints(this WebApplication app)
    {
        foreach (var endpoint in app.Services.GetRequiredService<IEnumerable<IApiEndpoint>>())
        {
            endpoint.MapEndpoint(app);
        }

        return app;
    }
}
