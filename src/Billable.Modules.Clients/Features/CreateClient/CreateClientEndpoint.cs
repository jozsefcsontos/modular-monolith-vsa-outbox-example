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
        app.MapPost(ClientRoutes.Base, async (
                CreateClientRequest request,
                IValidator<CreateClientRequest> validator,
                CreateClientHandler handler,
                CancellationToken ct) =>
            {
                var validation = await validator.ValidateRequestAsync(request, ct);
                if (!validation.IsSuccess)
                {
                    return validation.ToMinimalApiResult();
                }

                var result = await handler.HandleAsync(request, ct);
                return result.ToMinimalApiResult();
            })
            .WithName("CreateClient")
            .WithTags(ClientRoutes.Tag)
            .Produces<ClientResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
}
