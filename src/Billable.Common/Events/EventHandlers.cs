using Billable.Common.Domain;

namespace Billable.Common.Events;

/// <summary>
/// Handles a domain event <b>inside the transaction</b> of the <c>SaveChanges</c> that saves the aggregate
/// which raised it. If it throws, nothing is saved.
/// </summary>
/// <remarks>
/// Allowed: change this module's data through the same <c>DbContext</c>, and publish integration events
/// (<see cref="IEventPublisher"/>). Not allowed: anything outside the database (e-mail, HTTP, another module's API),
/// because the transaction may still roll back. Use <see cref="IAfterCommitDomainEventHandler{TEvent}"/> for that.
/// </remarks>
public interface IDomainEventHandler<in TEvent>
    where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken);
}

/// <summary>
/// A handler delivered by the outbox: <b>after the commit, at least once</b>. Implement one of the derived
/// interfaces, not this one.
/// </summary>
/// <remarks>
/// Throw when retrying can help (a timeout, a deadlock): the message is retried with backoff and dead-lettered
/// after the configured number of attempts. Return normally when retrying cannot help (the business rules refused):
/// the message counts as handled. Because a message can arrive more than once, the handler must be idempotent.
/// </remarks>
public interface IOutboxConsumer<in TMessage>
{
    Task HandleAsync(TMessage message, CancellationToken cancellationToken);
}

/// <summary>Handles an integration event published by another module. Delivered by the publisher's outbox.</summary>
public interface IIntegrationEventHandler<in TEvent> : IOutboxConsumer<TEvent>
    where TEvent : IIntegrationEvent;

/// <summary>
/// Handles a domain event of its own module <b>after the commit</b>, through the outbox: the place for side
/// effects outside the database, such as sending an e-mail.
/// </summary>
public interface IAfterCommitDomainEventHandler<in TEvent> : IOutboxConsumer<TEvent>
    where TEvent : IDomainEvent;
