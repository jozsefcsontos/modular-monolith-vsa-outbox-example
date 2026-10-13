using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.PublicApi;

namespace Billable.Modules.Invoicing.Features.IssueInvoice;

/// <summary>Translates the module-internal domain event into the public integration event.</summary>
internal sealed class InvoiceIssuedDomainEventHandler(IEventPublisher eventPublisher)
    : IDomainEventHandler<InvoiceIssuedDomainEvent>
{
    public Task OnHandle(InvoiceIssuedDomainEvent message, CancellationToken cancellationToken) =>
        eventPublisher.PublishAsync(
            new InvoiceIssuedIntegrationEvent(message.InvoiceId, message.ClientId, message.Number, message.TimeEntryIds),
            cancellationToken);
}
