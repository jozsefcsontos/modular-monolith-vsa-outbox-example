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
        app.MapPost($"{InvoiceRoutes.ById}/credit-notes", async (
                Guid invoiceId,
                IssueCreditNoteRequest request,
                IValidator<IssueCreditNoteRequest> validator,
                IssueCreditNoteHandler handler,
                CancellationToken ct) =>
            {
                var validation = await validator.ValidateRequestAsync(request, ct);
                if (!validation.IsSuccess)
                {
                    return validation.ToMinimalApiResult();
                }

                return (await handler.HandleAsync(invoiceId, request, ct)).ToMinimalApiResult();
            })
            .WithName("IssueCreditNote")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal sealed class IssueCreditNoteHandler(InvoicingDbContext db, TimeProvider timeProvider) : IHandler
{
    public async Task<Result<InvoiceResponse>> HandleAsync(Guid invoiceId, IssueCreditNoteRequest request, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null)
        {
            return InvoiceErrors.NotFound(invoiceId);
        }

        var result = invoice.IssueCreditNote(request.Amount, request.Reason, timeProvider.Today());
        if (!result.IsSuccess)
        {
            return result;
        }

        await db.SaveChangesAsync(ct);
        return invoice.ToResponse();
    }
}
