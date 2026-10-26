using Billable.Modules.Payments.Domain;
using Billable.Modules.Payments.PublicApi;

namespace Billable.Modules.Payments.Features.RecordPayment;

internal sealed class PaymentRecordedDomainEventHandler(IEventPublisher eventPublisher)
    : IDomainEventHandler<PaymentRecordedDomainEvent>
{
    public Task OnHandle(PaymentRecordedDomainEvent message, CancellationToken cancellationToken) =>
        eventPublisher.PublishAsync(
            new PaymentReceivedIntegrationEvent(message.PaymentId, message.InvoiceId, message.Amount, message.Currency, message.ReceivedOn),
            cancellationToken);
}
