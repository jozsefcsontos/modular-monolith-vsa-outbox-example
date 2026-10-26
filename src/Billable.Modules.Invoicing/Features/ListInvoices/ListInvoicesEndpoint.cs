using Billable.Common;
using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Features.Shared;
using Billable.Modules.Invoicing.Infrastructure;

namespace Billable.Modules.Invoicing.Features.ListInvoices;

internal sealed record ListInvoicesQuery(Guid? ClientId, InvoiceStatus? Status, bool OverdueOnly = false);

internal sealed record InvoiceSummaryResponse(
    Guid Id,
    Guid ClientId,
    string? Number,
    string Status,
    string Currency,
    DateOnly? DueOn,
    decimal Total,
    decimal OpenBalance);

/// <summary>A CQRS-style read: SQL projection into a DTO, no aggregate is loaded.</summary>
internal sealed class ListInvoicesEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet(InvoiceRoutes.Base, async ([AsParameters] ListInvoicesQuery q, InvoicingDbContext db, TimeProvider timeProvider, CancellationToken ct) =>
            {
                var invoices = db.Invoices.AsNoTracking();

                if (q.ClientId is not null)
                {
                    invoices = invoices.Where(i => i.ClientId == q.ClientId);
                }

                if (q.Status is not null)
                {
                    invoices = invoices.Where(i => i.Status == q.Status);
                }

                if (q.OverdueOnly)
                {
                    var today = timeProvider.Today();
                    invoices = invoices.Where(i =>
                        (i.Status == InvoiceStatus.Issued || i.Status == InvoiceStatus.PartiallyPaid) && i.DueOn < today);
                }

                return Results.Ok(await invoices
                    .OrderByDescending(i => i.CreatedAt)
                    .Select(i => new InvoiceSummaryResponse(
                        i.Id,
                        i.ClientId,
                        i.Number,
                        i.Status.ToString(),
                        i.Currency,
                        i.DueOn,
                        i.Total,
                        i.Total + i.LateFee - i.AmountPaid - i.AmountCredited))
                    .ToListAsync(ct));
            })
            .WithName("ListInvoices")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<List<InvoiceSummaryResponse>>();
}
