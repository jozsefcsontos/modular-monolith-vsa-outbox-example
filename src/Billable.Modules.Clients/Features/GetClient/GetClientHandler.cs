using Billable.Modules.Clients.Domain;
using Billable.Modules.Clients.Features.Shared;
using Billable.Modules.Clients.Infrastructure;

namespace Billable.Modules.Clients.Features.GetClient;

/// <summary>Query slice: projects straight from the DbContext, no aggregate involved.</summary>
internal sealed class GetClientHandler(ClientsDbContext db) : IHandler
{
    public async Task<Result<ClientResponse>> HandleAsync(Guid clientId, CancellationToken ct)
    {
        var client = await db.Clients
            .AsNoTracking()
            .Where(c => c.Id == clientId)
            .Select(ClientMappings.Projection)
            .SingleOrDefaultAsync(ct);

        return client is null ? ClientErrors.NotFound(clientId) : client;
    }
}
