using Billable.Modules.Invoicing.Domain;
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
        app.MapPost(InvoiceRoutes.Base, async Task<IResult> (
                CreateDraftInvoiceRequest request,
                IValidator<CreateDraftInvoiceRequest> validator,
                CreateDraftInvoiceHandler handler,
                CancellationToken ct) =>
            {
                if (await validator.ValidateRequestAsync(request, ct) is { } invalid)
                {
                    return invalid;
                }

                var result = await handler.HandleAsync(request, ct);
                return result switch
                {
                    InvoiceResponse invoice => TypedResults.Created($"{InvoiceRoutes.Base}/{invoice.Id}", invoice),
                    ClientNotFound error => ApiProblems.NotFound(error),
                };
            })
            .WithName("CreateDraftInvoice")
            .WithTags(InvoiceRoutes.Tag)
            .Produces<InvoiceResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
