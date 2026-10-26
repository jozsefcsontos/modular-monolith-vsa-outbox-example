using Billable.Modules.Invoicing.Features.Shared;

namespace Billable.Modules.Invoicing.Features.IssueInvoice;

internal sealed class IssueInvoiceEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost($"{InvoiceRoutes.ById}/issue", async (Guid invoiceId, IssueInvoiceHandler handler, CancellationToken ct) =>
                (await handler.HandleAsync(invoiceId, ct)).ToMinimalApiResult())
            .WithName("IssueInvoice")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
