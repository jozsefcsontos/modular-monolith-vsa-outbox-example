using Billable.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SlimMessageBus;

namespace Billable.Common.Persistence;

/// <summary>
/// Dispatches domain events raised by aggregates after the changes are saved.
/// In-memory only: handlers run synchronously in the same DI scope, and an exception in a
/// handler surfaces to the caller after the data is already committed (there is no outbox).
/// </summary>
internal sealed class PublishDomainEventsInterceptor(IMessageBus bus) : SaveChangesInterceptor
{
    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            await PublishDomainEventsAsync(eventData.Context, cancellationToken);
        }

        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    private async Task PublishDomainEventsAsync(DbContext context, CancellationToken cancellationToken)
    {
        var domainEvents = context.ChangeTracker
            .Entries<Entity>()
            .Select(entry => entry.Entity)
            .SelectMany(entity =>
            {
                var events = entity.DomainEvents.ToList();
                entity.ClearDomainEvents();
                return events;
            })
            .ToList();

        foreach (var domainEvent in domainEvents)
        {
            await bus.Publish(domainEvent, cancellationToken: cancellationToken);
        }
    }
}
