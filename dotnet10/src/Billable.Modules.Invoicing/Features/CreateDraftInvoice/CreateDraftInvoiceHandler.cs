using Billable.Modules.Clients.PublicApi;
using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Features.Shared;
using Billable.Modules.Invoicing.Infrastructure;
using Billable.Modules.TimeTracking.PublicApi;

namespace Billable.Modules.Invoicing.Features.CreateDraftInvoice;

/// <summary>Reads from two other modules through their public APIs, then lets the aggregate build itself.</summary>
internal sealed class CreateDraftInvoiceHandler(
    InvoicingDbContext db,
    IClientsModuleApi clients,
    ITimeTrackingModuleApi timeTracking,
    TimeProvider timeProvider) : IHandler
{
    public async Task<Result<InvoiceResponse>> HandleAsync(CreateDraftInvoiceRequest request, CancellationToken ct)
    {
        var client = await clients.GetBillingProfileAsync(request.ClientId, ct);
        if (client is null)
        {
            return InvoiceErrors.ClientNotFound(request.ClientId);
        }

        var unbilled = await timeTracking.GetUnbilledTimeAsync(request.ClientId, request.PeriodFrom, request.PeriodTo, ct);

        var invoice = Invoice.CreateDraft(client.ClientId, client.Currency, timeProvider.GetUtcNow());
        foreach (var entry in unbilled)
        {
            var added = invoice.AddTimeLine(
                entry.TimeEntryId,
                $"{entry.Date:yyyy-MM-dd} · {entry.ProjectName} · {entry.Description}",
                entry.Hours,
                client.HourlyRate);

            if (!added.IsSuccess)
            {
                return added;
            }
        }

        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(ct);

        return Result.Created(invoice.ToResponse(), $"{InvoiceRoutes.Base}/{invoice.Id}");
    }
}
