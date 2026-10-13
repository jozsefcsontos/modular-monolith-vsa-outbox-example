using Billable.Common.Domain;
using SlimMessageBus;

namespace Billable.Common.Events;

/// <summary>Handles a domain event raised by an aggregate of the same module.</summary>
public interface IDomainEventHandler<in TEvent> : IConsumer<TEvent>
    where TEvent : IDomainEvent;

/// <summary>Handles an integration event published by another module.</summary>
public interface IIntegrationEventHandler<in TEvent> : IConsumer<TEvent>
    where TEvent : IIntegrationEvent;
