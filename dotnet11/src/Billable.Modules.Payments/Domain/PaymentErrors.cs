namespace Billable.Modules.Payments.Domain;

public sealed record InvoiceNotFound(Guid InvoiceId)
    : Error("Payments.InvoiceNotFound", $"Invoice '{InvoiceId}' was not found.");

public sealed record InvoiceNotPayable(Guid InvoiceId)
    : Error("Payments.InvoiceNotPayable", $"Invoice '{InvoiceId}' is not issued or is already settled.");

public sealed record CurrencyMismatch(string InvoiceCurrency, string PaymentCurrency)
    : Error("Payments.CurrencyMismatch", $"Invoice is in {InvoiceCurrency}, payment is in {PaymentCurrency}.");

public sealed record Overpayment(decimal Amount, decimal OpenBalance)
    : Error("Payments.Overpayment", $"Payment {Amount} exceeds the open balance {OpenBalance}.");
