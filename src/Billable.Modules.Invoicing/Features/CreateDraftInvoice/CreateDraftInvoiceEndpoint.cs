using Billable.Modules.Invoicing.Features.Shared;

namespace Billable.Modules.Invoicing.Features.CreateDraftInvoice;

/// <summary>Creates a draft from the client's unbilled time in the period.</summary>
internal sealed record CreateDraftInvoiceRequest(Guid ClientId, DateOnly PeriodFrom, DateOnly PeriodTo);

internal sealed class CreateDraftInvoiceValidator : AbstractValidator<CreateDraftInvoiceRequest>
{
    public CreateDraftInvoiceValidator()
    {
        RuleFor(x => x.ClientId).NotEmpty();
        RuleFor(x => x.PeriodTo).GreaterThanOrEqualTo(x => x.PeriodFrom);
    }
}

internal sealed class CreateDraftInvoiceEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost(InvoiceRoutes.Base, async (
                CreateDraftInvoiceRequest request,
                IValidator<CreateDraftInvoiceRequest> validator,
                CreateDraftInvoiceHandler handler,
                CancellationToken ct) =>
            {
                var validation = await validator.ValidateRequestAsync(request, ct);
                if (!validation.IsSuccess)
                {
                    return validation.ToMinimalApiResult();
                }

                return (await handler.HandleAsync(request, ct)).ToMinimalApiResult();
            })
            .WithName("CreateDraftInvoice")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
