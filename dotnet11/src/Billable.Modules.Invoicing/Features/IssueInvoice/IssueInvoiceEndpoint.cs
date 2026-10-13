using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Features.Shared;
using Billable.Modules.TimeTracking.PublicApi;

namespace Billable.Modules.Invoicing.Features.IssueInvoice;

internal sealed class IssueInvoiceEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost($"{InvoiceRoutes.ById}/issue", async Task<IResult> (Guid invoiceId, IssueInvoiceHandler handler, CancellationToken ct) =>
                // One arm per case; no default. A new case in IssueInvoiceResult breaks the build here.
                await handler.HandleAsync(invoiceId, ct) switch
                {
                    InvoiceResponse invoice => TypedResults.Ok(invoice),
                    InvoiceNotFound error => ApiProblems.NotFound(error),
                    ClientNotFound error => ApiProblems.NotFound(error),
                    InvoiceNotDraft error => ApiProblems.Conflict(error),
                    ClientOnHold error => ApiProblems.Conflict(error),
                    NothingToBill error => ApiProblems.Conflict(error),
                    TimeCannotBeBilled error => ApiProblems.Conflict(error),
                })
            .WithName("IssueInvoice")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
