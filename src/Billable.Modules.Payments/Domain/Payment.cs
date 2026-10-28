using Billable.Modules.Invoicing.PublicApi;

namespace Billable.Modules.Payments.Domain;

public enum PaymentStatus
{
    /// <summary>Recorded here; Invoicing applies it to the invoice after the commit.</summary>
    Recorded,

    /// <summary>Invoicing refused it (the invoice changed in between): received money that settles nothing.</summary>
    Unapplied,
}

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

    public PaymentStatus Status { get; private set; }

    public string? UnappliedReason { get; private set; }

    /// <summary>Idempotent: a payment that is already unapplied stays as it is.</summary>
    public void MarkUnapplied(string reason)
    {
        if (Status == PaymentStatus.Unapplied)
        {
            return;
        }

        Status = PaymentStatus.Unapplied;
        UnappliedReason = reason;
    }

    /// <param name="invoice">Facts about the invoice, read from the Invoicing public API.</param>
    public static Result<Payment> Record(InvoicePaymentInfo invoice, decimal amount, string currency, DateOnly receivedOn, string reference)
    {
        if (!invoice.AcceptsPayments)
        {
            return PaymentErrors.InvoiceNotPayable(invoice.InvoiceId);
        }

        if (!string.Equals(invoice.Currency, currency, StringComparison.OrdinalIgnoreCase))
        {
            return PaymentErrors.CurrencyMismatch(invoice.Currency, currency);
        }

        if (amount > invoice.OpenBalance)
        {
            return PaymentErrors.Overpayment(amount, invoice.OpenBalance);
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
            Status = PaymentStatus.Recorded,
        };

        payment.Raise(new PaymentRecordedDomainEvent(payment.Id, payment.InvoiceId, amount, payment.Currency, receivedOn));
        return payment;
    }
}

public sealed record PaymentRecordedDomainEvent(Guid PaymentId, Guid InvoiceId, decimal Amount, string Currency, DateOnly ReceivedOn) : DomainEvent;
