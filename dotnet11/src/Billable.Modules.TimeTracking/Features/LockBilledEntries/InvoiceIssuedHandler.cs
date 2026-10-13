using Billable.Modules.Invoicing.PublicApi;
using Billable.Modules.TimeTracking.Domain;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.LockBilledEntries;

/// <summary>
/// Integration event from Invoicing: lock every time entry that is now on an issued invoice.
/// A slice without an endpoint; its trigger is the event.
/// </summary>
internal sealed class InvoiceIssuedHandler(TimeTrackingDbContext db, ILogger<InvoiceIssuedHandler> logger)
    : IIntegrationEventHandler<InvoiceIssuedIntegrationEvent>
{
    public async Task OnHandle(InvoiceIssuedIntegrationEvent message, CancellationToken cancellationToken)
    {
        var entries = await db.TimeEntries
            .Where(e => message.TimeEntryIds.Contains(e.Id))
            .ToListAsync(cancellationToken);

        foreach (var entry in entries)
        {
            if (entry.MarkBilled(message.InvoiceId) is { } rejected)
            {
                // Invoicing checked this before issuing, so this is a race. Without an outbox
                // we cannot roll the invoice back: surface it loudly instead.
                var reason = rejected switch
                {
                    TimeEntryLocked locked => locked.Message,
                    TimeEntryNotBillable notBillable => notBillable.Message,
                };

                logger.LogError("Time entry {TimeEntryId} could not be locked for invoice {InvoiceNumber}: {Reason}",
                    entry.Id, message.Number, reason);
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Locked {Count} time entries billed on invoice {InvoiceNumber}", entries.Count, message.Number);
    }
}
