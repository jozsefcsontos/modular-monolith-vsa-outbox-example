namespace Billable.Common.Events;

/// <summary>
/// A fact published by one module for other modules. Integration events live in the
/// publishing module's <c>PublicApi</c> project: they are the only event types other modules may see.
/// </summary>
public interface IIntegrationEvent
{
    Guid EventId { get; }

    DateTimeOffset OccurredAt { get; }
}

public abstract record IntegrationEvent : IIntegrationEvent
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();

    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
}
