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
        app.MapPost($"{InvoiceRoutes.ById}/void", async (
                Guid invoiceId,
                VoidInvoiceRequest request,
                IValidator<VoidInvoiceRequest> validator,
                VoidInvoiceHandler handler,
                CancellationToken ct) =>
            {
                var validation = await validator.ValidateRequestAsync(request, ct);
                if (!validation.IsSuccess)
                {
                    return validation.ToMinimalApiResult();
                }

                return (await handler.HandleAsync(invoiceId, request.Reason, ct)).ToMinimalApiResult();
            })
            .WithName("VoidInvoice")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal sealed class VoidInvoiceHandler(InvoicingDbContext db) : IHandler
{
    public async Task<Result<InvoiceResponse>> HandleAsync(Guid invoiceId, string reason, CancellationToken ct)
    {
        var invoice = await db.Invoices.SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (invoice is null)
        {
            return InvoiceErrors.NotFound(invoiceId);
        }

        var result = invoice.Void(reason);
        if (!result.IsSuccess)
        {
            return result;
        }

        await db.SaveChangesAsync(ct);
        return invoice.ToResponse();
    }
}

/// <summary>
/// Voiding an issued invoice releases its time entries in TimeTracking. Runs inside the void's transaction:
/// the integration event goes to the outbox together with the voided invoice.
/// </summary>
internal sealed class InvoiceVoidedDomainEventHandler(IEventPublisher eventPublisher)
    : IDomainEventHandler<InvoiceVoidedDomainEvent>
{
    public Task HandleAsync(InvoiceVoidedDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        eventPublisher.Publish(new InvoiceVoidedIntegrationEvent(domainEvent.InvoiceId, domainEvent.TimeEntryIds));
        return Task.CompletedTask;
    }
}
