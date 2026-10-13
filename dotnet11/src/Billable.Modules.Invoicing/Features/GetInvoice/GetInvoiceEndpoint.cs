using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Features.Shared;
using Billable.Modules.Invoicing.Infrastructure;

namespace Billable.Modules.Invoicing.Features.GetInvoice;

internal sealed class GetInvoiceEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet(InvoiceRoutes.ById, async Task<IResult> (Guid invoiceId, InvoicingDbContext db, CancellationToken ct) =>
            {
                // Owned lines, credit notes and payments load with the invoice; no tracking for reads.
                var invoice = await db.Invoices.AsNoTracking().SingleOrDefaultAsync(i => i.Id == invoiceId, ct);

                return invoice is null
                    ? ApiProblems.NotFound(new InvoiceNotFound(invoiceId))
                    : TypedResults.Ok(invoice.ToResponse());
            })
            .WithName("GetInvoice")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
