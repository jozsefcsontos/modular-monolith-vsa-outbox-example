using Billable.Modules.Invoicing.PublicApi;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.ConfirmBilledEntries;

/// <summary>
/// Integration event from Invoicing: the invoice is issued, so the reservation of its time becomes final.
/// Idempotent: confirming a confirmed entry changes nothing.
/// </summary>
/// <remarks>
/// It does not depend on arriving first. If the invoice was voided meanwhile and the void was handled before this event,
/// the entries are already released and are not taken again (<c>TimeEntry.ConfirmBilled</c>).
/// </remarks>
internal sealed class InvoiceIssuedHandler(TimeTrackingDbContext db, ILogger<InvoiceIssuedHandler> logger)
    : IIntegrationEventHandler<InvoiceIssuedIntegrationEvent>
{
    public async Task HandleAsync(InvoiceIssuedIntegrationEvent message, CancellationToken cancellationToken)
    {
        var entries = await db.TimeEntries
            .Where(e => message.TimeEntryIds.Contains(e.Id))
            .ToListAsync(cancellationToken);

        var notReserved = entries.Where(e => !e.ConfirmBilled(message.InvoiceId)).Select(e => e.Id).ToList();

        await db.SaveChangesAsync(cancellationToken);

        if (notReserved.Count > 0)
        {
            // Voided in between (expected), or released by an expiry that ran before the issue committed (a request
            // slower than the reservation): then the time is on an issued invoice but billable again. Retrying can't help.
            logger.LogWarning("Invoice {InvoiceId} was issued, but entries {EntryIds} are no longer reserved for it",
                message.InvoiceId, notReserved);
        }
    }
}
