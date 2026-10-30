using System.Reflection;
using Billable.Common.Domain;
using Billable.Common.Events;
using Billable.Common.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Billable.Common.Persistence;

/// <summary>
/// Dispatches the domain events raised by aggregates <b>before</b> the changes are saved, so everything the handlers
/// do lands in the same transaction: their changes to this module's data, the integration events they publish and the
/// rows for after-commit handlers (both go to the outbox). If a handler throws, nothing is saved.
/// After the commit, it wakes the module's outbox processor.
/// </summary>
internal sealed class DispatchDomainEventsInterceptor(
    IServiceProvider serviceProvider,
    OutboxWriter outbox,
    OutboxSignal signal) : SaveChangesInterceptor
{
    /// <summary>Handlers may change aggregates that raise further events; this many rounds is a loop, not a design.</summary>
    private const int MaxRounds = 10;

    private static readonly MethodInfo DispatchMethod =
        typeof(DispatchDomainEventsInterceptor).GetMethod(nameof(DispatchTypedAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly HashSet<DbContext> _contextsWithNewMessages = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result) =>
        throw new NotSupportedException("Use SaveChangesAsync: domain event handlers are asynchronous.");

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context)
        {
            await DispatchDomainEventsAsync(context, cancellationToken);

            if (context.ChangeTracker.Entries<OutboxMessage>().Any(e => e.State == EntityState.Added))
            {
                _contextsWithNewMessages.Add(context);
            }
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && _contextsWithNewMessages.Remove(context))
        {
            signal.Notify(context.GetType());
        }

        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context)
        {
            _contextsWithNewMessages.Remove(context);
        }

        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private async Task DispatchDomainEventsAsync(DbContext context, CancellationToken cancellationToken)
    {
        using var _ = outbox.Begin(context);

        for (var round = 1; ; round++)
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

            if (domainEvents.Count == 0)
            {
                return;
            }

            if (round > MaxRounds)
            {
                throw new InvalidOperationException(
                    $"Domain event handlers kept raising new events for {MaxRounds} rounds; check for a cycle.");
            }

            foreach (var domainEvent in domainEvents)
            {
                // In-transaction handlers first, then rows for the after-commit handlers (if any).
                var dispatch = DispatchMethod.MakeGenericMethod(domainEvent.GetType())
                    .CreateDelegate<Func<IServiceProvider, IDomainEvent, CancellationToken, Task>>();
                await dispatch(serviceProvider, domainEvent, cancellationToken);

                outbox.Add(domainEvent, domainEvent.EventId, domainEvent.OccurredAt);
            }
        }
    }

    private static async Task DispatchTypedAsync<TEvent>(IServiceProvider serviceProvider, IDomainEvent domainEvent, CancellationToken cancellationToken)
        where TEvent : IDomainEvent
    {
        foreach (var handler in serviceProvider.GetServices<IDomainEventHandler<TEvent>>())
        {
            await handler.HandleAsync((TEvent)domainEvent, cancellationToken);
        }
    }
}
