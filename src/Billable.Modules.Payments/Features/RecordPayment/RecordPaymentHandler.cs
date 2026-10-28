using Billable.Modules.Invoicing.PublicApi;
using Billable.Modules.Payments.Domain;
using Billable.Modules.Payments.Features.Shared;
using Billable.Modules.Payments.Infrastructure;

namespace Billable.Modules.Payments.Features.RecordPayment;

internal sealed class RecordPaymentHandler(PaymentsDbContext db, IInvoicingModuleApi invoicing) : IHandler
{
    public async Task<Result<PaymentResponse>> HandleAsync(RecordPaymentRequest request, CancellationToken ct)
    {
        var invoice = await invoicing.GetPaymentInfoAsync(request.InvoiceId, ct);
        if (invoice is null)
        {
            return PaymentErrors.InvoiceNotFound(request.InvoiceId);
        }

        var recorded = Payment.Record(invoice, request.Amount, request.Currency, request.ReceivedOn, request.Reference);
        if (!recorded.IsSuccess)
        {
            return recorded.Map(p => p.ToResponse());
        }

        db.Payments.Add(recorded.Value);

        // PaymentRecordedDomainEvent → PaymentReceivedIntegrationEvent, saved in the outbox with the payment.
        // Invoicing applies it after the commit, so the invoice's balance follows a moment later.
        await db.SaveChangesAsync(ct);

        return Result.Created(recorded.Value.ToResponse(), $"{PaymentRoutes.Base}/{recorded.Value.Id}");
    }
}
