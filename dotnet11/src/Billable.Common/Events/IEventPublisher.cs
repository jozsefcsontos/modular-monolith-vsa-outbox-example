using SlimMessageBus;

namespace Billable.Common.Events;

/// <summary>Publishes integration events. Domain events are dispatched by the SaveChanges interceptor instead.</summary>
public interface IEventPublisher
{
    Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : IIntegrationEvent;
}

internal sealed class EventPublisher(IMessageBus bus) : IEventPublisher
{
    public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
        where TEvent : IIntegrationEvent =>
        bus.Publish(integrationEvent, cancellationToken: cancellationToken);
}
