using Billable.Modules.Clients.Domain;
using Billable.Modules.Clients.Features.Shared;
using Billable.Modules.Clients.Infrastructure;

namespace Billable.Modules.Clients.Features.ReleaseClient;

internal sealed class ReleaseClientEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost($"{ClientRoutes.ById}/release", async Task<IResult> (Guid clientId, ReleaseClientHandler handler, CancellationToken ct) =>
                await handler.HandleAsync(clientId, ct) switch
                {
                    Success => TypedResults.NoContent(),
                    ClientNotFound error => ApiProblems.NotFound(error),
                    ClientNotOnHold error => ApiProblems.Conflict(error),
                })
            .WithName("ReleaseClient")
            .WithTags(ClientRoutes.Tag)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal union ReleaseClientResult(Success, ClientNotFound, ClientNotOnHold);

internal sealed class ReleaseClientHandler(ClientsDbContext db) : IHandler
{
    public async Task<ReleaseClientResult> HandleAsync(Guid clientId, CancellationToken ct)
    {
        var client = await db.Clients.FindAsync([clientId], ct);
        if (client is null)
        {
            return new ClientNotFound(clientId);
        }

        if (client.Release() is { } rejected)
        {
            return rejected;
        }

        await db.SaveChangesAsync(ct);
        return new Success();
    }
}
