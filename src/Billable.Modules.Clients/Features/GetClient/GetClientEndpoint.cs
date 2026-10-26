using Billable.Modules.Clients.Features.Shared;

namespace Billable.Modules.Clients.Features.GetClient;

internal sealed class GetClientEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet(ClientRoutes.ById, async (Guid clientId, GetClientHandler handler, CancellationToken ct) =>
                (await handler.HandleAsync(clientId, ct)).ToMinimalApiResult())
            .WithName("GetClient")
            .WithTags(ClientRoutes.Tag)
            .Produces<ClientResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
