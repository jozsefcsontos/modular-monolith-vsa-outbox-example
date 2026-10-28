using Billable.Common.Outbox;

namespace Billable.Common.Events;

/// <summary>
/// Publishes integration events by writing them to the outbox of the module whose <c>SaveChanges</c> is running.
/// They are saved in the same transaction as the change that caused them, and delivered after the commit.
/// </summary>
/// <remarks>
/// Call it only from an <see cref="IDomainEventHandler{TEvent}"/>: aggregates raise domain events, and a domain
/// event handler translates one into an integration event. Anywhere else it throws.
/// </remarks>
public interface IEventPublisher
{
    void Publish<TEvent>(TEvent integrationEvent)
        where TEvent : IIntegrationEvent;
}

internal sealed class EventPublisher(OutboxWriter outbox) : IEventPublisher
{
    public void Publish<TEvent>(TEvent integrationEvent)
        where TEvent : IIntegrationEvent =>
        outbox.Add(integrationEvent, integrationEvent.EventId, integrationEvent.OccurredAt);
}
