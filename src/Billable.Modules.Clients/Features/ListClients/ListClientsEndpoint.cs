using Billable.Modules.Clients.Features.Shared;
using Billable.Modules.Clients.Infrastructure;

namespace Billable.Modules.Clients.Features.ListClients;

/// <summary>
/// A trivial read: endpoint and query in one file. Split into a handler only when it grows.
/// </summary>
internal sealed class ListClientsEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet(ClientRoutes.Base, async (bool? onHold, ClientsDbContext db, CancellationToken ct) =>
            {
                var query = db.Clients.AsNoTracking();
                if (onHold is not null)
                {
                    query = query.Where(c => c.IsOnHold == onHold);
                }

                var clients = await query
                    .OrderBy(c => c.Name)
                    .Select(ClientMappings.Projection)
                    .ToListAsync(ct);

                return Results.Ok(clients);
            })
            .WithName("ListClients")
            .WithTags(ClientRoutes.Tag)
            .Produces<List<ClientResponse>>();
}
