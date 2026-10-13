using Billable.Modules.Invoicing.PublicApi;
using Billable.Modules.Payments.Domain;
using Billable.Modules.Payments.Features.Shared;
using Billable.Modules.Payments.Infrastructure;

namespace Billable.Modules.Payments.Features.RecordPayment;

internal union RecordPaymentResult(PaymentResponse, InvoiceNotFound, InvoiceNotPayable, CurrencyMismatch, Overpayment);

internal sealed class RecordPaymentHandler(PaymentsDbContext db, IInvoicingModuleApi invoicing) : IHandler
{
    public async Task<RecordPaymentResult> HandleAsync(RecordPaymentRequest request, CancellationToken ct)
    {
        var invoice = await invoicing.GetPaymentInfoAsync(request.InvoiceId, ct);
        if (invoice is null)
        {
            return new InvoiceNotFound(request.InvoiceId);
        }

        return Payment.Record(invoice, request.Amount, request.Currency, request.ReceivedOn, request.Reference) switch
        {
            Payment payment => await SaveAsync(payment, ct),
            InvoiceNotPayable notPayable => notPayable,
            CurrencyMismatch mismatch => mismatch,
            Overpayment overpayment => overpayment,
        };
    }

    private async Task<PaymentResponse> SaveAsync(Payment payment, CancellationToken ct)
    {
        db.Payments.Add(payment);

        // PaymentRecordedDomainEvent → PaymentReceivedIntegrationEvent → Invoicing applies it,
        // all synchronously inside this call (in-memory bus).
        await db.SaveChangesAsync(ct);

        return payment.ToResponse();
    }
}
