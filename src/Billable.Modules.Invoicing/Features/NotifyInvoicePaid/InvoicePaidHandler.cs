using Billable.Modules.Invoicing.Domain;

namespace Billable.Modules.Invoicing.Features.NotifyInvoicePaid;

/// <summary>
/// A domain event handled inside its own module, <b>after the commit</b>: a receipt must not go out for a payment
/// whose transaction then rolls back. In a real system this would send an e-mail; here it only logs.
/// No other module needs to know, so no integration event.
/// </summary>
internal sealed class InvoicePaidHandler(ILogger<InvoicePaidHandler> logger) : IAfterCommitDomainEventHandler<InvoicePaidDomainEvent>
{
    public Task HandleAsync(InvoicePaidDomainEvent message, CancellationToken cancellationToken)
    {
        logger.LogInformation("Invoice {InvoiceNumber} of client {ClientId} is fully paid; sending receipt", message.Number, message.ClientId);
        return Task.CompletedTask;
    }
}
