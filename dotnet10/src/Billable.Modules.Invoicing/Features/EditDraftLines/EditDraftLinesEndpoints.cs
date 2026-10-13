using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Features.Shared;
using Billable.Modules.Invoicing.Infrastructure;

namespace Billable.Modules.Invoicing.Features.EditDraftLines;

// Two tiny use cases that always change together, kept in one slice.

internal sealed record AddInvoiceLineRequest(string Description, decimal Quantity, decimal UnitPrice);

internal sealed class AddInvoiceLineValidator : AbstractValidator<AddInvoiceLineRequest>
{
    public AddInvoiceLineValidator()
    {
        RuleFor(x => x.Description).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Quantity).GreaterThan(0);
        RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0);
    }
}

internal sealed class EditDraftLinesEndpoints : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost($"{InvoiceRoutes.ById}/lines", async (
                Guid invoiceId,
                AddInvoiceLineRequest request,
                IValidator<AddInvoiceLineRequest> validator,
                EditDraftLinesHandler handler,
                CancellationToken ct) =>
            {
                var validation = await validator.ValidateRequestAsync(request, ct);
                if (!validation.IsSuccess)
                {
                    return validation.ToMinimalApiResult();
                }

                return (await handler.AddAsync(invoiceId, request, ct)).ToMinimalApiResult();
            })
            .WithName("AddInvoiceLine")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        app.MapDelete($"{InvoiceRoutes.ById}/lines/{{lineId:guid}}", async (
                Guid invoiceId,
                Guid lineId,
                EditDraftLinesHandler handler,
                CancellationToken ct) =>
                (await handler.RemoveAsync(invoiceId, lineId, ct)).ToMinimalApiResult())
            .WithName("RemoveInvoiceLine")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}

internal sealed class EditDraftLinesHandler(InvoicingDbContext db) : IHandler
{
    public Task<Result<InvoiceResponse>> AddAsync(Guid invoiceId, AddInvoiceLineRequest request, CancellationToken ct) =>
        ChangeAsync(invoiceId, invoice => invoice.AddManualLine(request.Description, request.Quantity, request.UnitPrice), ct);

    public Task<Result<InvoiceResponse>> RemoveAsync(Guid invoiceId, Guid lineId, CancellationToken ct) =>
        ChangeAsync(invoiceId, invoice => invoice.RemoveLine(lineId), ct);

    private async Task<Result<InvoiceResponse>> ChangeAsync(Guid invoiceId, Func<Invoice, Result> change, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null)
        {
            return InvoiceErrors.NotFound(invoiceId);
        }

        var result = change(invoice);
        if (!result.IsSuccess)
        {
            return result;
        }

        await db.SaveChangesAsync(ct);
        return invoice.ToResponse();
    }
}
