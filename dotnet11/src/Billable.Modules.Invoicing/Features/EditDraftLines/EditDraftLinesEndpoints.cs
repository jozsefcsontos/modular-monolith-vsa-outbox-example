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
        app.MapPost($"{InvoiceRoutes.ById}/lines", async Task<IResult> (
                Guid invoiceId,
                AddInvoiceLineRequest request,
                IValidator<AddInvoiceLineRequest> validator,
                EditDraftLinesHandler handler,
                CancellationToken ct) =>
            {
                if (await validator.ValidateRequestAsync(request, ct) is { } invalid)
                {
                    return invalid;
                }

                var result = await handler.AddAsync(invoiceId, request, ct);
                return result switch
                {
                    InvoiceResponse invoice => TypedResults.Ok(invoice),
                    InvoiceNotFound error => ApiProblems.NotFound(error),
                    InvoiceNotDraft error => ApiProblems.Conflict(error),
                    InvalidInvoiceLine error => ApiProblems.BadRequest(error),
                };
            })
            .WithName("AddInvoiceLine")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        app.MapDelete($"{InvoiceRoutes.ById}/lines/{{lineId:guid}}", async Task<IResult> (
                Guid invoiceId,
                Guid lineId,
                EditDraftLinesHandler handler,
                CancellationToken ct) =>
                await handler.RemoveAsync(invoiceId, lineId, ct) switch
                {
                    InvoiceResponse invoice => TypedResults.Ok(invoice),
                    InvoiceNotFound error => ApiProblems.NotFound(error),
                    InvoiceLineNotFound error => ApiProblems.NotFound(error),
                    InvoiceNotDraft error => ApiProblems.Conflict(error),
                })
            .WithName("RemoveInvoiceLine")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}

internal union AddInvoiceLineResult(InvoiceResponse, InvoiceNotFound, InvoiceNotDraft, InvalidInvoiceLine);

internal union RemoveInvoiceLineResult(InvoiceResponse, InvoiceNotFound, InvoiceNotDraft, InvoiceLineNotFound);

internal sealed class EditDraftLinesHandler(InvoicingDbContext db) : IHandler
{
    public async Task<AddInvoiceLineResult> AddAsync(Guid invoiceId, AddInvoiceLineRequest request, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null)
        {
            return new InvoiceNotFound(invoiceId);
        }

        if (invoice.AddManualLine(request.Description, request.Quantity, request.UnitPrice) is { } rejected)
        {
            return rejected switch
            {
                InvoiceNotDraft notDraft => notDraft,
                InvalidInvoiceLine invalid => invalid,
            };
        }

        await db.SaveChangesAsync(ct);
        return invoice.ToResponse();
    }

    public async Task<RemoveInvoiceLineResult> RemoveAsync(Guid invoiceId, Guid lineId, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null)
        {
            return new InvoiceNotFound(invoiceId);
        }

        if (invoice.RemoveLine(lineId) is { } rejected)
        {
            return rejected switch
            {
                InvoiceNotDraft notDraft => notDraft,
                InvoiceLineNotFound notFound => notFound,
            };
        }

        await db.SaveChangesAsync(ct);
        return invoice.ToResponse();
    }
}
