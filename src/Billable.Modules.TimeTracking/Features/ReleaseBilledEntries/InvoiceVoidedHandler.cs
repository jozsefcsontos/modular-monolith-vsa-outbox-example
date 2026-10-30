using Billable.Modules.Invoicing.PublicApi;

namespace Billable.Modules.TimeTracking.Features.ReleaseBilledEntries;

/// <summary>
/// Integration event from Invoicing: entries of a voided invoice become billable again.
/// Idempotent: releasing entries that are already released changes nothing.
/// </summary>
internal sealed class InvoiceVoidedHandler(ReleaseBilledEntriesHandler handler)
    : IIntegrationEventHandler<InvoiceVoidedIntegrationEvent>
{
    public Task HandleAsync(InvoiceVoidedIntegrationEvent message, CancellationToken cancellationToken) =>
        handler.HandleAsync(message.InvoiceId, cancellationToken);
}
