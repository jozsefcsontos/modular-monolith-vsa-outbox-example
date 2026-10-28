using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Billable.Common.Outbox;

/// <summary>
/// Adds outbox rows to the <c>DbContext</c> that is currently saving (one per scope). The
/// <c>DispatchDomainEventsInterceptor</c> opens a write window while it dispatches domain events; outside that
/// window there is no transaction to join, so writing throws.
/// </summary>
internal sealed class OutboxWriter(OutboxConsumers consumers, TimeProvider timeProvider)
{
    private DbContext? _current;

    public IDisposable Begin(DbContext context)
    {
        var previous = _current;
        _current = context;
        return new Window(this, previous);
    }

    /// <summary>Writes one row per consumer of the message's type. A message nobody consumes writes nothing.</summary>
    public void Add(object message, Guid eventId, DateTimeOffset occurredAt)
    {
        var context = _current ?? throw new InvalidOperationException(
            "Integration events can only be published by a domain event handler, while SaveChanges dispatches the " +
            "domain events: that is how they join the transaction. Raise a domain event from the aggregate and " +
            "translate it in an IDomainEventHandler.");

        var messageType = message.GetType();
        var targets = consumers.For(messageType).ToList();
        if (targets.Count == 0)
        {
            return;
        }

        var content = JsonSerializer.Serialize(message, messageType);
        var now = timeProvider.GetUtcNow();

        foreach (var consumer in targets)
        {
            context.Set<OutboxMessage>().Add(new OutboxMessage
            {
                Id = Guid.CreateVersion7(),
                EventId = eventId,
                MessageType = consumer.MessageTypeName,
                Consumer = consumer.Name,
                Content = content,
                OccurredAt = occurredAt,
                TraceParent = Activity.Current?.Id,
                NextAttemptAt = now,
            });
        }
    }

    private sealed class Window(OutboxWriter writer, DbContext? previous) : IDisposable
    {
        public void Dispose() => writer._current = previous;
    }
}
