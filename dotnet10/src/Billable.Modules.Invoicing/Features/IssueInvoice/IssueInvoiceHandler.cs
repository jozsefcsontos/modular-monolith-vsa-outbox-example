using Billable.Common;
using Billable.Modules.Clients.PublicApi;
using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Features.Shared;
using Billable.Modules.Invoicing.Infrastructure;
using Billable.Modules.TimeTracking.PublicApi;

namespace Billable.Modules.Invoicing.Features.IssueInvoice;

/// <remarks>
/// The richest handler in the example, and still only orchestration:
/// gather facts from other modules, ask the aggregate, take a number, issue, save.
/// The aggregate raises <see cref="InvoiceIssuedDomainEvent"/>; it is dispatched after SaveChanges.
/// </remarks>
internal sealed class IssueInvoiceHandler(
    InvoicingDbContext db,
    IClientsModuleApi clients,
    ITimeTrackingModuleApi timeTracking,
    TimeProvider timeProvider) : IHandler
{
    public async Task<Result<InvoiceResponse>> HandleAsync(Guid invoiceId, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null)
        {
            return InvoiceErrors.NotFound(invoiceId);
        }

        var client = await clients.GetBillingProfileAsync(invoice.ClientId, ct);
        if (client is null)
        {
            return InvoiceErrors.ClientNotFound(invoice.ClientId);
        }

        var canIssue = invoice.CanBeIssued(client.IsOnHold);
        if (!canIssue.IsSuccess)
        {
            return canIssue;
        }

        // A draft is a snapshot: its time may have been billed elsewhere, changed or deleted since.
        // Lock it first, with a command: TimeTracking may refuse, and a refusal must stop the issue.
        // The conflict is passed on as is (TimeTracking.TimeCannotBeBilled).
        var timeEntryIds = invoice.Lines.Where(l => l.TimeEntryId is not null).Select(l => l.TimeEntryId!.Value).ToList();
        var locked = await timeTracking.LockEntriesAsync(invoice.Id, timeEntryIds, ct);
        if (!locked.IsSuccess)
        {
            return locked;
        }

        // The lock is committed in TimeTracking's own DbContext. If the invoice is not saved, undo it.
        try
        {
            var today = timeProvider.Today();
            var number = $"INV-{today.Year}-{await db.NextInvoiceNumberAsync(ct):D5}";

            var issued = invoice.Issue(number, today, client.PaymentTermDays, client.IsOnHold);
            if (!issued.IsSuccess)
            {
                await timeTracking.ReleaseEntriesAsync(invoice.Id, CancellationToken.None);
                return issued;
            }

            await db.SaveChangesAsync(ct);
        }
        catch when (!IsSaved(invoice))
        {
            // CancellationToken.None: the undo must run even when the request was cancelled.
            await timeTracking.ReleaseEntriesAsync(invoice.Id, CancellationToken.None);
            throw;
        }

        return invoice.ToResponse();
    }

    /// <summary>
    /// True once the issue is committed. Domain event handlers run after the commit, inside SaveChanges,
    /// so an exception from SaveChanges does not by itself mean the invoice was not saved.
    /// </summary>
    private bool IsSaved(Invoice invoice) =>
        invoice.Status == InvoiceStatus.Issued && db.Entry(invoice).State == EntityState.Unchanged;
}
