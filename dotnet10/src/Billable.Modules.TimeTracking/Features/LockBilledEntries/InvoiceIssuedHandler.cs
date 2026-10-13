using Billable.Modules.Invoicing.PublicApi;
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
            var result = entry.MarkBilled(message.InvoiceId);
            if (!result.IsSuccess)
            {
                // Invoicing checked this before issuing, so this is a race. Without an outbox
                // we cannot roll the invoice back: surface it loudly instead.
                logger.LogError("Time entry {TimeEntryId} could not be locked for invoice {InvoiceNumber}: {Errors}",
                    entry.Id, message.Number, string.Join("; ", result.Errors));
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Locked {Count} time entries billed on invoice {InvoiceNumber}", entries.Count, message.Number);
    }
}
