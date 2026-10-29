using Billable.Common;
using Billable.Modules.Clients.PublicApi;
using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Features.Shared;
using Billable.Modules.Invoicing.Infrastructure;
using Billable.Modules.Invoicing.PublicApi;
using Billable.Modules.TimeTracking.PublicApi;

namespace Billable.Modules.Invoicing.Features.IssueInvoice;

/// <remarks>
/// The richest handler in the example, and still only orchestration:
/// gather facts from other modules, ask the aggregate, take a number, issue, save.
/// The aggregate raises <see cref="InvoiceIssuedDomainEvent"/>; it is dispatched inside SaveChanges, before the commit.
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
        // Reserve it first, with a command: TimeTracking may refuse, and a refusal must stop the issue.
        // The conflict is passed on as is (TimeTracking.TimeCannotBeBilled).
        var timeEntryIds = invoice.Lines.Where(l => l.TimeEntryId is not null).Select(l => l.TimeEntryId!.Value).ToList();
        var reserved = await timeTracking.ReserveEntriesAsync(invoice.Id, timeEntryIds, ct);
        if (!reserved.IsSuccess)
        {
            return reserved;
        }

        // The reservation is committed in TimeTracking. Nothing below has to undo it: if the invoice is not saved,
        // the reservation expires; if it is, InvoiceIssued (in the outbox, same transaction) confirms it.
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

/// <summary>
/// Confirms the reserved time in TimeTracking. Runs inside the issue's transaction, so the event is stored if and only
/// if the invoice is issued.
/// </summary>
internal sealed class InvoiceIssuedDomainEventHandler(IEventPublisher eventPublisher)
    : IDomainEventHandler<InvoiceIssuedDomainEvent>
{
    public Task HandleAsync(InvoiceIssuedDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        eventPublisher.Publish(new InvoiceIssuedIntegrationEvent(domainEvent.InvoiceId, domainEvent.TimeEntryIds));
        return Task.CompletedTask;
    }
}
