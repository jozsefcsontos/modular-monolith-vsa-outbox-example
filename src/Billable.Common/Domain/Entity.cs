namespace Billable.Common.Domain;

/// <summary>
/// Base class for aggregates. Aggregates raise domain events; the
/// <c>PublishDomainEventsInterceptor</c> dispatches them after <c>SaveChanges</c>.
/// Handlers never publish domain events themselves.
/// </summary>
public abstract class Entity
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public Guid Id { get; protected init; }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
}
