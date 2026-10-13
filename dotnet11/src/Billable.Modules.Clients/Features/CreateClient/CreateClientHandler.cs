using Billable.Modules.Clients.Domain;
using Billable.Modules.Clients.Features.Shared;
using Billable.Modules.Clients.Infrastructure;

namespace Billable.Modules.Clients.Features.CreateClient;

/// <summary>Every way this use case can end. The endpoint must map each one (the compiler checks).</summary>
internal union CreateClientResult(ClientResponse, ClientEmailTaken, InvalidClientTerms);

internal sealed class CreateClientHandler(ClientsDbContext db, ILogger<CreateClientHandler> logger) : IHandler
{
    public async Task<CreateClientResult> HandleAsync(CreateClientRequest request, CancellationToken ct)
    {
        if (await db.Clients.AnyAsync(c => c.Email == request.Email, ct))
        {
            return new ClientEmailTaken(request.Email);
        }

        return Client.Create(request.Name, request.Email, request.HourlyRate, request.Currency, request.PaymentTermDays) switch
        {
            Client client => await SaveAsync(client, ct),
            InvalidClientTerms invalid => invalid,
        };
    }

    private async Task<ClientResponse> SaveAsync(Client client, CancellationToken ct)
    {
        db.Clients.Add(client);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Client {ClientId} created", client.Id);
        return client.ToResponse();
    }
}
