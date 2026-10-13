using Billable.Modules.Clients.Domain;
using Billable.Modules.Clients.Features.Shared;
using Billable.Modules.Clients.Infrastructure;

namespace Billable.Modules.Clients.Features.ChangeClientTerms;

internal sealed class ChangeClientTermsHandler(ClientsDbContext db) : IHandler
{
    public async Task<Result<ClientResponse>> HandleAsync(Guid clientId, ChangeClientTermsRequest request, CancellationToken ct)
    {
        var client = await db.Clients.FindAsync([clientId], ct);
        if (client is null)
        {
            return ClientErrors.NotFound(clientId);
        }

        var result = client.ChangeTerms(request.HourlyRate, request.PaymentTermDays);
        if (!result.IsSuccess)
        {
            return result;
        }

        await db.SaveChangesAsync(ct);
        return client.ToResponse();
    }
}
