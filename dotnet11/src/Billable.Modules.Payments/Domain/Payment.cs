using Billable.Modules.Invoicing.PublicApi;

namespace Billable.Modules.Payments.Domain;

public union RecordPaymentOutcome(Payment, InvoiceNotPayable, CurrencyMismatch, Overpayment);

public sealed class Payment : Entity
{
    private Payment()
    {
    }

    public Guid InvoiceId { get; private set; }

    public Guid ClientId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = null!;

    public DateOnly ReceivedOn { get; private set; }

    public string Reference { get; private set; } = null!;

    /// <param name="invoice">Facts about the invoice, read from the Invoicing public API.</param>
    public static RecordPaymentOutcome Record(InvoicePaymentInfo invoice, decimal amount, string currency, DateOnly receivedOn, string reference)
    {
        if (!invoice.AcceptsPayments)
        {
            return new InvoiceNotPayable(invoice.InvoiceId);
        }

        if (!string.Equals(invoice.Currency, currency, StringComparison.OrdinalIgnoreCase))
        {
            return new CurrencyMismatch(invoice.Currency, currency);
        }

        if (amount > invoice.OpenBalance)
        {
            return new Overpayment(amount, invoice.OpenBalance);
        }

        var payment = new Payment
        {
            Id = Guid.CreateVersion7(),
            InvoiceId = invoice.InvoiceId,
            ClientId = invoice.ClientId,
            Amount = amount,
            Currency = invoice.Currency,
            ReceivedOn = receivedOn,
            Reference = reference,
        };

        payment.Raise(new PaymentRecordedDomainEvent(payment.Id, payment.InvoiceId, amount, payment.Currency, receivedOn));
        return payment;
    }
}

public sealed record PaymentRecordedDomainEvent(Guid PaymentId, Guid InvoiceId, decimal Amount, string Currency, DateOnly ReceivedOn) : DomainEvent;
