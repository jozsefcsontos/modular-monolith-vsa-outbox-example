namespace Billable.Modules.Invoicing.Domain;

public sealed record InvoiceNotFound(Guid InvoiceId)
    : Error("Invoicing.NotFound", $"Invoice '{InvoiceId}' was not found.");

public sealed record ClientNotFound(Guid ClientId)
    : Error("Invoicing.ClientNotFound", $"Client '{ClientId}' was not found.");

public sealed record InvoiceLineNotFound(Guid LineId)
    : Error("Invoicing.LineNotFound", $"Invoice line '{LineId}' was not found.");

public sealed record InvoiceNotDraft(Guid InvoiceId)
    : Error("Invoicing.NotDraft", $"Invoice '{InvoiceId}' is not a draft; issued invoices are immutable, use a credit note.");

public sealed record InvoiceNotOpen(Guid InvoiceId)
    : Error("Invoicing.NotOpen", $"Invoice '{InvoiceId}' is not issued or is already settled.");

public sealed record ClientOnHold(Guid ClientId)
    : Error("Invoicing.ClientOnHold", $"Client '{ClientId}' is on hold; invoices cannot be issued.");

public sealed record NothingToBill(Guid InvoiceId)
    : Error("Invoicing.NothingToBill", $"Invoice '{InvoiceId}' has no billable amount.");

public sealed record TimeEntryAlreadyOnInvoice(Guid TimeEntryId)
    : Error("Invoicing.TimeEntryAlreadyOnInvoice", $"Time entry '{TimeEntryId}' is already on this invoice.");

public sealed record TimeAlreadyBilled(IReadOnlyList<Guid> TimeEntryIds)
    : Error("Invoicing.TimeAlreadyBilled", $"Time entries already billed on another invoice: {string.Join(", ", TimeEntryIds)}.");

public sealed record InvoiceAlreadyVoid(Guid InvoiceId)
    : Error("Invoicing.AlreadyVoid", $"Invoice '{InvoiceId}' is already void.");

public sealed record InvoiceHasSettlements(Guid InvoiceId)
    : Error("Invoicing.CannotVoid", $"Invoice '{InvoiceId}' has payments or credit notes; issue a credit note instead.");

public sealed record AmountExceedsBalance(decimal Amount, decimal OpenBalance)
    : Error("Invoicing.AmountExceedsBalance", $"Amount {Amount} must be positive and at most the open balance {OpenBalance}.");

public sealed record InvoiceNotOverdue(Guid InvoiceId)
    : Error("Invoicing.NotOverdue", $"Invoice '{InvoiceId}' is not overdue.");

public sealed record LateFeeAlreadyApplied(Guid InvoiceId)
    : Error("Invoicing.LateFeeAlreadyApplied", $"Invoice '{InvoiceId}' already has a late fee.");

public sealed record InvalidInvoiceLine()
    : Error("Invoicing.InvalidLine", "Quantity must be positive and unit price non-negative.");
