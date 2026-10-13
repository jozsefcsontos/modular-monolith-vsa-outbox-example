using Billable.Common;
using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Features.Shared;
using Billable.Modules.Invoicing.Infrastructure;

namespace Billable.Modules.Invoicing.Features.IssueCreditNote;

internal sealed record IssueCreditNoteRequest(decimal Amount, string Reason);

internal sealed class IssueCreditNoteValidator : AbstractValidator<IssueCreditNoteRequest>
{
    public IssueCreditNoteValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

internal sealed class IssueCreditNoteEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost($"{InvoiceRoutes.ById}/credit-notes", async Task<IResult> (
                Guid invoiceId,
                IssueCreditNoteRequest request,
                IValidator<IssueCreditNoteRequest> validator,
                IssueCreditNoteHandler handler,
                CancellationToken ct) =>
            {
                if (await validator.ValidateRequestAsync(request, ct) is { } invalid)
                {
                    return invalid;
                }

                var result = await handler.HandleAsync(invoiceId, request, ct);
                return result switch
                {
                    InvoiceResponse invoice => TypedResults.Ok(invoice),
                    InvoiceNotFound error => ApiProblems.NotFound(error),
                    InvoiceNotOpen error => ApiProblems.Conflict(error),
                    AmountExceedsBalance error => ApiProblems.Conflict(error),
                };
            })
            .WithName("IssueCreditNote")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal union IssueCreditNoteResult(InvoiceResponse, InvoiceNotFound, InvoiceNotOpen, AmountExceedsBalance);

internal sealed class IssueCreditNoteHandler(InvoicingDbContext db, TimeProvider timeProvider) : IHandler
{
    public async Task<IssueCreditNoteResult> HandleAsync(Guid invoiceId, IssueCreditNoteRequest request, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null)
        {
            return new InvoiceNotFound(invoiceId);
        }

        if (invoice.IssueCreditNote(request.Amount, request.Reason, timeProvider.Today()) is { } rejected)
        {
            return rejected switch
            {
                InvoiceNotOpen notOpen => notOpen,
                AmountExceedsBalance tooMuch => tooMuch,
            };
        }

        await db.SaveChangesAsync(ct);
        return invoice.ToResponse();
    }
}
