using Billable.Modules.Invoicing.PublicApi;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.ReleaseBilledEntries;

/// <summary>Integration event from Invoicing: entries of a voided invoice become billable again.</summary>
internal sealed class InvoiceVoidedHandler(TimeTrackingDbContext db, ILogger<InvoiceVoidedHandler> logger)
    : IIntegrationEventHandler<InvoiceVoidedIntegrationEvent>
{
    public async Task OnHandle(InvoiceVoidedIntegrationEvent message, CancellationToken cancellationToken)
    {
        var entries = await db.TimeEntries
            .Where(e => e.InvoiceId == message.InvoiceId)
            .ToListAsync(cancellationToken);

        foreach (var entry in entries)
        {
            entry.ReleaseFrom(message.InvoiceId);
        }

        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Released {Count} time entries of voided invoice {InvoiceId}", entries.Count, message.InvoiceId);
    }
}
