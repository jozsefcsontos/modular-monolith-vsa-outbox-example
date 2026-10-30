using Billable.Modules.Invoicing.PublicApi;
using Billable.Modules.Payments.Infrastructure;

namespace Billable.Modules.Payments.Features.MarkPaymentUnapplied;

/// <summary>
/// Integration event from Invoicing: the payment was recorded here but refused by its invoice. Marks it
/// <c>Unapplied</c>, so it shows up for follow-up (refund it, or apply it elsewhere). Idempotent.
/// </summary>
internal sealed class PaymentNotAppliedHandler(PaymentsDbContext db, ILogger<PaymentNotAppliedHandler> logger)
    : IIntegrationEventHandler<PaymentNotAppliedIntegrationEvent>
{
    public async Task HandleAsync(PaymentNotAppliedIntegrationEvent message, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.SingleOrDefaultAsync(p => p.Id == message.PaymentId, cancellationToken);
        if (payment is null)
        {
            logger.LogError("Invoicing refused unknown payment {PaymentId}", message.PaymentId);
            return;
        }

        payment.MarkUnapplied(message.Reason);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogWarning("Payment {PaymentId} is unapplied: {Reason}", message.PaymentId, message.Reason);
    }
}
