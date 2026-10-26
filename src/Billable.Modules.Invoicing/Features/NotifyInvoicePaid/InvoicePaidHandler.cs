using Billable.Modules.Invoicing.Domain;

namespace Billable.Modules.Invoicing.Features.NotifyInvoicePaid;

/// <summary>
/// A domain event handled inside its own module. In a real system this would send a receipt
/// e-mail; here it only logs. No other module needs to know, so no integration event.
/// </summary>
internal sealed class InvoicePaidHandler(ILogger<InvoicePaidHandler> logger) : IDomainEventHandler<InvoicePaidDomainEvent>
{
    public Task OnHandle(InvoicePaidDomainEvent message, CancellationToken cancellationToken)
    {
        logger.LogInformation("Invoice {InvoiceNumber} of client {ClientId} is fully paid; sending receipt", message.Number, message.ClientId);
        return Task.CompletedTask;
    }
}
