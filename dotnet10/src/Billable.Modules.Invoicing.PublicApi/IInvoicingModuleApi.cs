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

/// <summary>An invoice was issued. The listed time entries are now billed and must be locked.</summary>
public sealed record InvoiceIssuedIntegrationEvent(
    Guid InvoiceId,
    Guid ClientId,
    string Number,
    IReadOnlyList<Guid> TimeEntryIds) : IntegrationEvent;

/// <summary>An issued invoice was voided. The listed time entries become billable again.</summary>
public sealed record InvoiceVoidedIntegrationEvent(
    Guid InvoiceId,
    IReadOnlyList<Guid> TimeEntryIds) : IntegrationEvent;
