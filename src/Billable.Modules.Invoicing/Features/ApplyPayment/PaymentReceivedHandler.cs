using Billable.Modules.Invoicing.Infrastructure;
using Billable.Modules.Payments.PublicApi;

namespace Billable.Modules.Invoicing.Features.ApplyPayment;

/// <summary>
/// Integration event from Payments: apply the payment to the invoice's balance. Delivered by the outbox at least once;
/// <c>Invoice.ApplyPayment</c> ignores a payment it has already applied, so a repeat changes nothing.
/// </summary>
/// <remarks>
/// Infrastructure failures (timeouts, a concurrent update of the invoice) are thrown, and the outbox retries.
/// A missing invoice or a refused payment won't change by retrying, so they are logged, not thrown.
/// </remarks>
internal sealed class PaymentReceivedHandler(InvoicingDbContext db, ILogger<PaymentReceivedHandler> logger)
    : IIntegrationEventHandler<PaymentReceivedIntegrationEvent>
{
    public async Task HandleAsync(PaymentReceivedIntegrationEvent message, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == message.InvoiceId, cancellationToken);
        if (invoice is null)
        {
            logger.LogError("Payment {PaymentId} references unknown invoice {InvoiceId}", message.PaymentId, message.InvoiceId);
            return;
        }

        var result = invoice.ApplyPayment(message.PaymentId, message.Amount, message.ReceivedOn);
        if (!result.IsSuccess)
        {
            // Payments validated the balance before recording, so this is a race (e.g. a credit note in between).
            logger.LogError("Payment {PaymentId} could not be applied to invoice {InvoiceId}: {Errors}",
                message.PaymentId, message.InvoiceId, string.Join("; ", result.Errors));
            return;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
