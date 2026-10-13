using Billable.Modules.Invoicing.Domain;
using Billable.Modules.Invoicing.Features.Shared;
using Billable.Modules.Invoicing.Infrastructure;
using Billable.Modules.Invoicing.PublicApi;

namespace Billable.Modules.Invoicing.Features.VoidInvoice;

internal sealed record VoidInvoiceRequest(string Reason);

internal sealed class VoidInvoiceValidator : AbstractValidator<VoidInvoiceRequest>
{
    public VoidInvoiceValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}

internal sealed class VoidInvoiceEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost($"{InvoiceRoutes.ById}/void", async Task<IResult> (
                Guid invoiceId,
                VoidInvoiceRequest request,
                IValidator<VoidInvoiceRequest> validator,
                VoidInvoiceHandler handler,
                CancellationToken ct) =>
            {
                if (await validator.ValidateRequestAsync(request, ct) is { } invalid)
                {
                    return invalid;
                }

                var result = await handler.HandleAsync(invoiceId, request.Reason, ct);
                return result switch
                {
                    InvoiceResponse invoice => TypedResults.Ok(invoice),
                    InvoiceNotFound error => ApiProblems.NotFound(error),
                    InvoiceAlreadyVoid error => ApiProblems.Conflict(error),
                    InvoiceHasSettlements error => ApiProblems.Conflict(error),
                };
            })
            .WithName("VoidInvoice")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal union VoidInvoiceResult(InvoiceResponse, InvoiceNotFound, InvoiceAlreadyVoid, InvoiceHasSettlements);

internal sealed class VoidInvoiceHandler(InvoicingDbContext db) : IHandler
{
    public async Task<VoidInvoiceResult> HandleAsync(Guid invoiceId, string reason, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null)
        {
            return new InvoiceNotFound(invoiceId);
        }

        if (invoice.Void(reason) is { } rejected)
        {
            return rejected switch
            {
                InvoiceAlreadyVoid alreadyVoid => alreadyVoid,
                InvoiceHasSettlements settled => settled,
            };
        }

        await db.SaveChangesAsync(ct);
        return invoice.ToResponse();
    }
}

/// <summary>Voiding an issued invoice releases its time entries in TimeTracking.</summary>
internal sealed class InvoiceVoidedDomainEventHandler(IEventPublisher eventPublisher)
    : IDomainEventHandler<InvoiceVoidedDomainEvent>
{
    public Task OnHandle(InvoiceVoidedDomainEvent message, CancellationToken cancellationToken) =>
        eventPublisher.PublishAsync(new InvoiceVoidedIntegrationEvent(message.InvoiceId, message.TimeEntryIds), cancellationToken);
}
