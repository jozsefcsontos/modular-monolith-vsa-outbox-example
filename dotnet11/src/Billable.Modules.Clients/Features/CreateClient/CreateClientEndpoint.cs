using Billable.Modules.Clients.Domain;
using Billable.Modules.Clients.Features.Shared;

namespace Billable.Modules.Clients.Features.CreateClient;

internal sealed record CreateClientRequest(
    string Name,
    string Email,
    decimal HourlyRate,
    string Currency,
    int PaymentTermDays);

internal sealed class CreateClientEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost(ClientRoutes.Base, async Task<IResult> (
                CreateClientRequest request,
                IValidator<CreateClientRequest> validator,
                CreateClientHandler handler,
                CancellationToken ct) =>
            {
                if (await validator.ValidateRequestAsync(request, ct) is { } invalid)
                {
                    return invalid;
                }

                var result = await handler.HandleAsync(request, ct);
                return result switch
                {
                    ClientResponse client => TypedResults.Created($"{ClientRoutes.Base}/{client.Id}", client),
                    ClientEmailTaken error => ApiProblems.Conflict(error),
                    InvalidClientTerms error => ApiProblems.BadRequest(error),
                };
            })
            .WithName("CreateClient")
            .WithTags(ClientRoutes.Tag)
            .Produces<ClientResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
}
