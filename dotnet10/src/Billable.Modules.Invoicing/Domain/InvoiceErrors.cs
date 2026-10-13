namespace Billable.Modules.Invoicing.Domain;

internal static class InvoiceErrors
{
    public static Result NotFound(Guid invoiceId) =>
        Result.NotFound($"Invoicing.NotFound: invoice '{invoiceId}' was not found.");

    public static Result ClientNotFound(Guid clientId) =>
        Result.NotFound($"Invoicing.ClientNotFound: client '{clientId}' was not found.");

    public static Result LineNotFound(Guid lineId) =>
        Result.NotFound($"Invoicing.LineNotFound: invoice line '{lineId}' was not found.");

    public static Result NotDraft(Guid invoiceId) =>
        Result.Conflict($"Invoicing.NotDraft: invoice '{invoiceId}' is not a draft; issued invoices are immutable, use a credit note.");

    public static Result NotOpen(Guid invoiceId) =>
        Result.Conflict($"Invoicing.NotOpen: invoice '{invoiceId}' is not issued or is already settled.");

    public static Result ClientOnHold(Guid clientId) =>
        Result.Conflict($"Invoicing.ClientOnHold: client '{clientId}' is on hold; invoices cannot be issued.");

    public static Result NothingToBill(Guid invoiceId) =>
        Result.Conflict($"Invoicing.NothingToBill: invoice '{invoiceId}' has no billable amount.");

    public static Result TimeEntryAlreadyOnInvoice(Guid timeEntryId) =>
        Result.Conflict($"Invoicing.TimeEntryAlreadyOnInvoice: time entry '{timeEntryId}' is already on this invoice.");

    public static Result TimeAlreadyBilled(IEnumerable<Guid> timeEntryIds) =>
        Result.Conflict($"Invoicing.TimeAlreadyBilled: time entries already billed on another invoice: {string.Join(", ", timeEntryIds)}.");

    public static Result AlreadyVoid(Guid invoiceId) =>
        Result.Conflict($"Invoicing.AlreadyVoid: invoice '{invoiceId}' is already void.");

    public static Result CannotVoidWithSettlements(Guid invoiceId) =>
        Result.Conflict($"Invoicing.CannotVoid: invoice '{invoiceId}' has payments or credit notes; issue a credit note instead.");

    public static Result AmountExceedsBalance(decimal amount, decimal openBalance) =>
        Result.Conflict($"Invoicing.AmountExceedsBalance: amount {amount} must be positive and at most the open balance {openBalance}.");

    public static Result NotOverdue(Guid invoiceId) =>
        Result.Conflict($"Invoicing.NotOverdue: invoice '{invoiceId}' is not overdue.");

    public static Result LateFeeAlreadyApplied(Guid invoiceId) =>
        Result.Conflict($"Invoicing.LateFeeAlreadyApplied: invoice '{invoiceId}' already has a late fee.");

    public static Result InvalidLine =>
        Result.Invalid(new ValidationError("Line", "Quantity must be positive and unit price non-negative.", "Invoicing.InvalidLine", ValidationSeverity.Error));
}
