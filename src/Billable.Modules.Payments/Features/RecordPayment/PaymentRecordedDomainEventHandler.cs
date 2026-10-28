using Billable.Modules.Payments.Domain;
using Billable.Modules.Payments.PublicApi;

namespace Billable.Modules.Payments.Features.RecordPayment;

/// <summary>
/// Tells Invoicing about the payment. Runs inside the payment's transaction: the integration event goes to the
/// outbox together with the payment, so it can't be lost, and Invoicing receives it after the commit.
/// </summary>
internal sealed class PaymentRecordedDomainEventHandler(IEventPublisher eventPublisher)
    : IDomainEventHandler<PaymentRecordedDomainEvent>
{
    public Task HandleAsync(PaymentRecordedDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        eventPublisher.Publish(new PaymentReceivedIntegrationEvent(
            domainEvent.PaymentId, domainEvent.InvoiceId, domainEvent.Amount, domainEvent.Currency, domainEvent.ReceivedOn));
        return Task.CompletedTask;
    }
}
