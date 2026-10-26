using System.Reflection;
using Billable.Common.Domain;
using Microsoft.Extensions.DependencyInjection;
using SlimMessageBus.Host;
using SlimMessageBus.Host.Memory;

namespace Billable.Common.Events;

public static class EventBusExtensions
{
    /// <summary>
    /// Configures SlimMessageBus (in-memory) for domain and integration events only.
    /// Use cases are NOT dispatched through the bus: endpoints call handlers directly.
    /// </summary>
    /// <param name="assemblies">Module assemblies and their PublicApi assemblies.</param>
    public static IServiceCollection AddEventBus(this IServiceCollection services, params Assembly[] assemblies)
    {
        services.AddSlimMessageBus(mbb =>
        {
            // Declares a consumer (and its producer) for every IConsumer<T> implementation.
            mbb.WithProviderMemory().AutoDeclareFrom(assemblies);

            foreach (var assembly in assemblies)
            {
                mbb.AddServicesFromAssembly(assembly);
            }

            // The memory bus throws when publishing a type without a declared producer,
            // so declare one for every event type that nobody consumes (yet).
            var declared = mbb.Settings.Producers.Select(p => p.MessageType).ToHashSet();

            var unconsumedEventTypes = assemblies
                .SelectMany(a => a.GetTypes())
                .Where(t => t is { IsAbstract: false, IsInterface: false }
                            && (typeof(IDomainEvent).IsAssignableFrom(t) || typeof(IIntegrationEvent).IsAssignableFrom(t)))
                .Where(t => !declared.Contains(t));

            foreach (var eventType in unconsumedEventTypes)
            {
                mbb.Produce(eventType, x => x.DefaultTopic(eventType.Name));
            }
        });

        services.AddScoped<IEventPublisher, EventPublisher>();

        return services;
    }
}
