using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Infrastructure;
using Billable.Modules.Payments.PublicApi;

namespace Billable.Modules.Invoicing.Features.ApplyPayment;

/// <summary>Integration event from Payments: apply the payment to the invoice's balance.</summary>
internal sealed class PaymentReceivedHandler(InvoicingDbContext db, ILogger<PaymentReceivedHandler> logger)
    : IIntegrationEventHandler<PaymentReceivedIntegrationEvent>
{
    public async Task OnHandle(PaymentReceivedIntegrationEvent message, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == message.InvoiceId, cancellationToken);
        if (invoice is null)
        {
            logger.LogError("Payment {PaymentId} references unknown invoice {InvoiceId}", message.PaymentId, message.InvoiceId);
            return;
        }

        if (invoice.ApplyPayment(message.PaymentId, message.Amount, message.ReceivedOn) is { } rejected)
        {
            // Payments validated the balance before recording, so this is a race (e.g. a credit
            // note in between). In-memory events have no retry/outbox: log for manual follow-up.
            var reason = rejected switch
            {
                InvoiceNotOpen notOpen => notOpen.Message,
                AmountExceedsBalance tooMuch => tooMuch.Message,
            };

            logger.LogError("Payment {PaymentId} could not be applied to invoice {InvoiceId}: {Reason}",
                message.PaymentId, message.InvoiceId, reason);
            return;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
