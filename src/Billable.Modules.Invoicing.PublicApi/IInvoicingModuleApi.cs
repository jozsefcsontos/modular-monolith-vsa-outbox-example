using Billable.Common.Events;

namespace Billable.Modules.Invoicing.PublicApi;

public interface IInvoicingModuleApi
{
    Task<InvoicePaymentInfo?> GetPaymentInfoAsync(Guid invoiceId, CancellationToken cancellationToken = default);
}

public sealed record InvoicePaymentInfo(
    Guid InvoiceId,
    Guid ClientId,
    string Currency,
    decimal OpenBalance,
    bool AcceptsPayments);

/// <summary>
/// A payment recorded by Payments could not be applied to its invoice (the invoice is no longer open, or its balance
/// dropped below the amount after Payments checked it). The money was received but settles nothing.
/// </summary>
public sealed record PaymentNotAppliedIntegrationEvent(
    Guid PaymentId,
    Guid InvoiceId,
    string Reason) : IntegrationEvent;

/// <summary>An issued invoice was voided. The listed time entries become billable again.</summary>
public sealed record InvoiceVoidedIntegrationEvent(
    Guid InvoiceId,
    IReadOnlyList<Guid> TimeEntryIds) : IntegrationEvent;
