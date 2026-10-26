using Billable.Common.Events;

namespace Billable.Modules.Payments.PublicApi;

/// <summary>A client payment was recorded against an invoice.</summary>
public sealed record PaymentReceivedIntegrationEvent(
    Guid PaymentId,
    Guid InvoiceId,
    decimal Amount,
    string Currency,
    DateOnly ReceivedOn) : IntegrationEvent;
