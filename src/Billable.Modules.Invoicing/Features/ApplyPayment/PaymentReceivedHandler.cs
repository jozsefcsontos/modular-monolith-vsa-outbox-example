using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Infrastructure;
using Billable.Modules.Invoicing.PublicApi;
using Billable.Modules.Payments.PublicApi;

namespace Billable.Modules.Invoicing.Features.ApplyPayment;

/// <summary>
/// Integration event from Payments: apply the payment to the invoice's balance. Delivered by the outbox at least once;
/// <c>Invoice.ApplyPayment</c> ignores a payment it has already applied, so a repeat changes nothing.
/// </summary>
/// <remarks>
/// Infrastructure failures (timeouts, a concurrent update of the invoice) are thrown, and the outbox retries.
/// A refusal won't change by retrying, so it is not thrown either: the invoice records it, and Payments hears
/// about it through <c>PaymentNotApplied</c>. A rejection is a fact, not only a log line.
/// </remarks>
internal sealed class PaymentReceivedHandler(InvoicingDbContext db, ILogger<PaymentReceivedHandler> logger)
    : IIntegrationEventHandler<PaymentReceivedIntegrationEvent>
{
    public async Task HandleAsync(PaymentReceivedIntegrationEvent message, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == message.InvoiceId, cancellationToken);
        if (invoice is null)
        {
            // Payments checked the invoice through IInvoicingModuleApi, and invoices are never deleted: a bug, not a race.
            logger.LogError("Payment {PaymentId} references unknown invoice {InvoiceId}", message.PaymentId, message.InvoiceId);
            return;
        }

        var applied = invoice.ApplyPayment(message.PaymentId, message.Amount, message.ReceivedOn);
        if (!applied.IsSuccess)
        {
            // Payments validated the balance before recording, so this is a race (e.g. a credit note in between).
            var reason = string.Join("; ", applied.Errors);
            invoice.RefusePayment(message.PaymentId, reason);

            logger.LogWarning("Payment {PaymentId} could not be applied to invoice {InvoiceId}: {Reason}",
                message.PaymentId, message.InvoiceId, reason);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Tells Payments about the refusal, in the same transaction as the invoice's (unchanged) state.</summary>
internal sealed class PaymentRefusedDomainEventHandler(IEventPublisher eventPublisher)
    : IDomainEventHandler<PaymentRefusedDomainEvent>
{
    public Task HandleAsync(PaymentRefusedDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        eventPublisher.Publish(new PaymentNotAppliedIntegrationEvent(domainEvent.PaymentId, domainEvent.InvoiceId, domainEvent.Reason));
        return Task.CompletedTask;
    }
}
