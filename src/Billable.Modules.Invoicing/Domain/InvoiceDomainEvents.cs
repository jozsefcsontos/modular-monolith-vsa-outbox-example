namespace Billable.Modules.Invoicing.Domain;

// Domain events stay inside the module. Handlers translate them to integration events when other modules need to
// know (see Features/IssueInvoice, VoidInvoice, ApplyPayment).

public sealed record InvoiceIssuedDomainEvent(Guid InvoiceId, Guid ClientId, string Number, IReadOnlyList<Guid> TimeEntryIds) : DomainEvent;

public sealed record InvoiceVoidedDomainEvent(Guid InvoiceId, IReadOnlyList<Guid> TimeEntryIds) : DomainEvent;

public sealed record InvoicePaidDomainEvent(Guid InvoiceId, Guid ClientId, string Number) : DomainEvent;

public sealed record PaymentRefusedDomainEvent(Guid InvoiceId, Guid PaymentId, string Reason) : DomainEvent;
