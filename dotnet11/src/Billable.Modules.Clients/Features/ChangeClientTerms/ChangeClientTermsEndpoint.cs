using Billable.Modules.Clients.Domain;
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
        app.MapPut($"{ClientRoutes.ById}/terms", async Task<IResult> (
                Guid clientId,
                ChangeClientTermsRequest request,
                IValidator<ChangeClientTermsRequest> validator,
                ChangeClientTermsHandler handler,
                CancellationToken ct) =>
            {
                if (await validator.ValidateRequestAsync(request, ct) is { } invalid)
                {
                    return invalid;
                }

                var result = await handler.HandleAsync(clientId, request, ct);
                return result switch
                {
                    ClientResponse client => TypedResults.Ok(client),
                    ClientNotFound error => ApiProblems.NotFound(error),
                    InvalidClientTerms error => ApiProblems.BadRequest(error),
                };
            })
            .WithName("ChangeClientTerms")
            .WithTags(ClientRoutes.Tag)
            .Produces<ClientResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
