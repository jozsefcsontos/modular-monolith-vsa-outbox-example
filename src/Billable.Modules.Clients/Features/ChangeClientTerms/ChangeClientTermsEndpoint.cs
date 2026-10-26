using Billable.Modules.Clients.Features.Shared;

namespace Billable.Modules.Clients.Features.ChangeClientTerms;

internal sealed record ChangeClientTermsRequest(decimal HourlyRate, int PaymentTermDays);

internal sealed class ChangeClientTermsValidator : AbstractValidator<ChangeClientTermsRequest>
{
    public ChangeClientTermsValidator()
    {
        RuleFor(x => x.HourlyRate).GreaterThan(0);
        RuleFor(x => x.PaymentTermDays).InclusiveBetween(0, 120);
    }
}

internal sealed class ChangeClientTermsEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut($"{ClientRoutes.ById}/terms", async (
                Guid clientId,
                ChangeClientTermsRequest request,
                IValidator<ChangeClientTermsRequest> validator,
                ChangeClientTermsHandler handler,
                CancellationToken ct) =>
            {
                var validation = await validator.ValidateRequestAsync(request, ct);
                if (!validation.IsSuccess)
                {
                    return validation.ToMinimalApiResult();
                }

                return (await handler.HandleAsync(clientId, request, ct)).ToMinimalApiResult();
            })
            .WithName("ChangeClientTerms")
            .WithTags(ClientRoutes.Tag)
            .Produces<ClientResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
