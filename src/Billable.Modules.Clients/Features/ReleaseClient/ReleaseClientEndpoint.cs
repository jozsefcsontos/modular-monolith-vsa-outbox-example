using Billable.Modules.Clients.Domain;
using Billable.Modules.Clients.Features.Shared;
using Billable.Modules.Clients.Infrastructure;

namespace Billable.Modules.Clients.Features.ReleaseClient;

internal sealed class ReleaseClientEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost($"{ClientRoutes.ById}/release", async (Guid clientId, ReleaseClientHandler handler, CancellationToken ct) =>
                (await handler.HandleAsync(clientId, ct)).ToMinimalApiResult())
            .WithName("ReleaseClient")
            .WithTags(ClientRoutes.Tag)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal sealed class ReleaseClientHandler(ClientsDbContext db) : IHandler
{
    public async Task<Result> HandleAsync(Guid clientId, CancellationToken ct)
    {
        var client = await db.Clients.FindAsync([clientId], ct);
        if (client is null)
        {
            return ClientErrors.NotFound(clientId);
        }

        var result = client.Release();
        if (!result.IsSuccess)
        {
            return result;
        }

        await db.SaveChangesAsync(ct);
        return Result.NoContent();
    }
}
