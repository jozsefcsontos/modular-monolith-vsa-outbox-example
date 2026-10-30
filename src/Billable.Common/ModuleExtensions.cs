using System.Reflection;
using Billable.Common.Endpoints;
using Billable.Common.Events;
using Billable.Common.Outbox;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Billable.Common;

public static class ModuleExtensions
{
    /// <summary>Registers a module's handlers, event handlers, endpoints and validators by scanning its assembly.</summary>
    public static IServiceCollection AddModuleFeatures(this IServiceCollection services, Assembly assembly)
    {
        var types = assembly.DefinedTypes
            .Where(t => t is { IsAbstract: false, IsInterface: false })
            .ToList();

        foreach (var handler in types.Where(t => t.IsAssignableTo(typeof(IHandler))))
        {
            services.TryAddScoped(handler);
        }

        foreach (var type in types)
        {
            foreach (var contract in type.ImplementedInterfaces.Where(i => i.IsGenericType))
            {
                var definition = contract.GetGenericTypeDefinition();

                if (definition == typeof(IDomainEventHandler<>))
                {
                    // Run inside SaveChanges, resolved from the saving scope.
                    services.TryAddEnumerable(ServiceDescriptor.Scoped(contract, type));
                }
                else if (definition == typeof(IIntegrationEventHandler<>) || definition == typeof(IAfterCommitDomainEventHandler<>))
                {
                    // Delivered by the outbox: one row per consumer, resolved by its concrete type.
                    services.TryAddScoped(type);
                    services.AddSingleton(new OutboxConsumerRegistration(contract.GenericTypeArguments[0], type));
                }
            }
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
