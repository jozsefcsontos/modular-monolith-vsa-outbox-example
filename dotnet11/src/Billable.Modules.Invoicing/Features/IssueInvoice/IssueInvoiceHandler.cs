using Billable.Common;
using Billable.Modules.Clients.PublicApi;
using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Features.Shared;
using Billable.Modules.Invoicing.Infrastructure;
using Billable.Modules.TimeTracking.PublicApi;

namespace Billable.Modules.Invoicing.Features.IssueInvoice;

/// <summary>
/// The union showcase: the signature alone tells the caller every way issuing can end.
/// </summary>
internal union IssueInvoiceResult(
    InvoiceResponse,
    InvoiceNotFound,
    ClientNotFound,
    InvoiceNotDraft,
    ClientOnHold,
    NothingToBill,
    TimeCannotBeBilled);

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
    public async Task<IssueInvoiceResult> HandleAsync(Guid invoiceId, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null)
        {
            return new InvoiceNotFound(invoiceId);
        }

        var client = await clients.GetBillingProfileAsync(invoice.ClientId, ct);
        if (client is null)
        {
            return new ClientNotFound(invoice.ClientId);
        }

        if (invoice.CanBeIssued(client.IsOnHold) is { } cannotIssue)
        {
            return Rejected(cannotIssue);
        }

        // A draft is a snapshot: its time may have been billed elsewhere, changed or deleted since.
        // Lock it first, with a command: TimeTracking may refuse, and a refusal must stop the issue.
        var timeEntryIds = invoice.Lines.Where(l => l.TimeEntryId is not null).Select(l => l.TimeEntryId!.Value).ToList();
        if (await timeTracking.LockEntriesAsync(invoice.Id, timeEntryIds, ct) is TimeCannotBeBilled cannotBeBilled)
        {
            return cannotBeBilled;
        }

        // The lock is committed in TimeTracking's own DbContext. If the invoice is not saved, undo it.
        try
        {
            var today = timeProvider.Today();
            var number = $"INV-{today.Year}-{await db.NextInvoiceNumberAsync(ct):D5}";

            if (invoice.Issue(number, today, client.PaymentTermDays, client.IsOnHold) is { } rejected)
            {
                await timeTracking.ReleaseEntriesAsync(invoice.Id, CancellationToken.None);
                return Rejected(rejected);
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

    /// <summary>Widens the domain's union into the handler's. Unions don't convert into each other implicitly.</summary>
    private static IssueInvoiceResult Rejected(IssueRejection rejection) => rejection switch
    {
        InvoiceNotDraft notDraft => notDraft,
        ClientOnHold onHold => onHold,
        NothingToBill nothing => nothing,
    };
}
