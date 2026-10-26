using Billable.Modules.Invoicing.PublicApi;

namespace Billable.Modules.TimeTracking.Features.ReleaseBilledEntries;

/// <summary>Integration event from Invoicing: entries of a voided invoice become billable again.</summary>
internal sealed class InvoiceVoidedHandler(ReleaseBilledEntriesHandler handler)
    : IIntegrationEventHandler<InvoiceVoidedIntegrationEvent>
{
    public Task OnHandle(InvoiceVoidedIntegrationEvent message, CancellationToken cancellationToken) =>
        handler.HandleAsync(message.InvoiceId, cancellationToken);
}
