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

        // A draft is a snapshot: the same time may have been billed by another invoice since.
        var timeEntryIds = invoice.Lines.Where(l => l.TimeEntryId is not null).Select(l => l.TimeEntryId!.Value).ToList();
        var billedElsewhere = await timeTracking.GetBilledElsewhereAsync(timeEntryIds, invoice.Id, ct);
        if (billedElsewhere.Count > 0)
        {
            return InvoiceErrors.TimeAlreadyBilled(billedElsewhere);
        }

        var today = timeProvider.Today();
        var number = $"INV-{today.Year}-{await db.NextInvoiceNumberAsync(ct):D5}";

        var issued = invoice.Issue(number, today, client.PaymentTermDays, client.IsOnHold);
        if (!issued.IsSuccess)
        {
            return issued;
        }

        await db.SaveChangesAsync(ct);
        return invoice.ToResponse();
    }
}
