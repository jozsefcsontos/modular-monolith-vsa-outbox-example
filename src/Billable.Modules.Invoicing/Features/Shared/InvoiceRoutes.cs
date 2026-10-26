using Billable.Modules.Invoicing.Domain;

namespace Billable.Modules.Invoicing.Features.Shared;

internal static class InvoiceRoutes
{
    public const string Tag = "Invoices";
    public const string Base = "/invoices";
    public const string ById = "/invoices/{invoiceId:guid}";
}

internal sealed record InvoiceLineResponse(Guid Id, string Kind, string Description, decimal Quantity, decimal UnitPrice, decimal Amount, Guid? TimeEntryId);

internal sealed record CreditNoteResponse(Guid Id, decimal Amount, string Reason, DateOnly IssuedOn);

internal sealed record PaymentAllocationResponse(Guid PaymentId, decimal Amount, DateOnly ReceivedOn);

internal sealed record InvoiceResponse(
    Guid Id,
    Guid ClientId,
    string? Number,
    string Status,
    string Currency,
    DateOnly? IssuedOn,
    DateOnly? DueOn,
    decimal Total,
    decimal LateFee,
    decimal AmountPaid,
    decimal AmountCredited,
    decimal OpenBalance,
    IReadOnlyList<InvoiceLineResponse> Lines,
    IReadOnlyList<CreditNoteResponse> CreditNotes,
    IReadOnlyList<PaymentAllocationResponse> Payments);

internal static class InvoiceMappings
{
    public static InvoiceResponse ToResponse(this Invoice i) => new(
        i.Id,
        i.ClientId,
        i.Number,
        i.Status.ToString(),
        i.Currency,
        i.IssuedOn,
        i.DueOn,
        i.Total,
        i.LateFee,
        i.AmountPaid,
        i.AmountCredited,
        i.OpenBalance,
        i.Lines.Select(l => new InvoiceLineResponse(l.Id, l.Kind.ToString(), l.Description, l.Quantity, l.UnitPrice, l.Amount, l.TimeEntryId)).ToList(),
        i.CreditNotes.Select(n => new CreditNoteResponse(n.Id, n.Amount, n.Reason, n.IssuedOn)).ToList(),
        i.Payments.Select(p => new PaymentAllocationResponse(p.PaymentId, p.Amount, p.ReceivedOn)).ToList());
}
