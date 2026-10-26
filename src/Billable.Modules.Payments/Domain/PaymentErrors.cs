namespace Billable.Modules.Payments.Domain;

internal static class PaymentErrors
{
    public static Result InvoiceNotFound(Guid invoiceId) =>
        Result.NotFound($"Payments.InvoiceNotFound: invoice '{invoiceId}' was not found.");

    public static Result InvoiceNotPayable(Guid invoiceId) =>
        Result.Conflict($"Payments.InvoiceNotPayable: invoice '{invoiceId}' is not issued or is already settled.");

    public static Result CurrencyMismatch(string invoiceCurrency, string paymentCurrency) =>
        Result.Conflict($"Payments.CurrencyMismatch: invoice is in {invoiceCurrency}, payment is in {paymentCurrency}.");

    public static Result Overpayment(decimal amount, decimal openBalance) =>
        Result.Conflict($"Payments.Overpayment: payment {amount} exceeds the open balance {openBalance}.");
}
