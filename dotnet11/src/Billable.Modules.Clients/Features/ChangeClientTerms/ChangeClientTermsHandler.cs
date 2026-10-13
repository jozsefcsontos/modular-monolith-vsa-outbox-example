using Billable.Modules.Clients.Domain;
using Billable.Modules.Clients.Features.Shared;
using Billable.Modules.Clients.Infrastructure;

namespace Billable.Modules.Clients.Features.ChangeClientTerms;

internal union ChangeClientTermsResult(ClientResponse, ClientNotFound, InvalidClientTerms);

internal sealed class ChangeClientTermsHandler(ClientsDbContext db) : IHandler
{
    public async Task<ChangeClientTermsResult> HandleAsync(Guid clientId, ChangeClientTermsRequest request, CancellationToken ct)
    {
        var client = await db.Clients.FindAsync([clientId], ct);
        if (client is null)
        {
            return new ClientNotFound(clientId);
        }

        if (client.ChangeTerms(request.HourlyRate, request.PaymentTermDays) is { } invalid)
        {
            return invalid;
        }

        await db.SaveChangesAsync(ct);
        return client.ToResponse();
    }
}
