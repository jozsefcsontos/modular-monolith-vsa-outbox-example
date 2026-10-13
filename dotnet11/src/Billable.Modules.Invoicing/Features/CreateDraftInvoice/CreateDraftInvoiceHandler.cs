using Billable.Modules.Clients.PublicApi;
using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Features.Shared;
using Billable.Modules.Invoicing.Infrastructure;
using Billable.Modules.TimeTracking.PublicApi;

namespace Billable.Modules.Invoicing.Features.CreateDraftInvoice;

internal union CreateDraftInvoiceResult(InvoiceResponse, ClientNotFound);

/// <summary>Reads from two other modules through their public APIs, then lets the aggregate build itself.</summary>
internal sealed class CreateDraftInvoiceHandler(
    InvoicingDbContext db,
    IClientsModuleApi clients,
    ITimeTrackingModuleApi timeTracking,
    TimeProvider timeProvider) : IHandler
{
    public async Task<CreateDraftInvoiceResult> HandleAsync(CreateDraftInvoiceRequest request, CancellationToken ct)
    {
        var client = await clients.GetBillingProfileAsync(request.ClientId, ct);
        if (client is null)
        {
            return new ClientNotFound(request.ClientId);
        }

        var unbilled = await timeTracking.GetUnbilledTimeAsync(request.ClientId, request.PeriodFrom, request.PeriodTo, ct);

        var invoice = Invoice.CreateDraft(client.ClientId, client.Currency, timeProvider.GetUtcNow());
        foreach (var entry in unbilled)
        {
            var rejected = invoice.AddTimeLine(
                entry.TimeEntryId,
                $"{entry.Date:yyyy-MM-dd} · {entry.ProjectName} · {entry.Description}",
                entry.Hours,
                client.HourlyRate);

            // A fresh draft built from unbilled time cannot reject a line. The union makes us decide
            // what that means: it is a bug, not an expected outcome, so it is not part of the result.
            if (rejected is { } reason)
            {
                throw new InvalidOperationException($"Draft for client {client.ClientId} rejected time entry {entry.TimeEntryId}: {reason.Value}");
            }
        }

        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(ct);

        return invoice.ToResponse();
    }
}
