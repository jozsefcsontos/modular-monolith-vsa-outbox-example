using Billable.Modules.Clients.Domain;
using Billable.Modules.Clients.Features.Shared;
using Billable.Modules.Clients.Infrastructure;

namespace Billable.Modules.Clients.Features.CreateClient;

internal sealed class CreateClientHandler(ClientsDbContext db, ILogger<CreateClientHandler> logger) : IHandler
{
    public async Task<Result<ClientResponse>> HandleAsync(CreateClientRequest request, CancellationToken ct)
    {
        if (await db.Clients.AnyAsync(c => c.Email == request.Email, ct))
        {
            return ClientErrors.EmailTaken(request.Email);
        }

        var created = Client.Create(request.Name, request.Email, request.HourlyRate, request.Currency, request.PaymentTermDays);
        if (!created.IsSuccess)
        {
            return created.Map(c => c.ToResponse());
        }

        var client = created.Value;
        db.Clients.Add(client);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Client {ClientId} created", client.Id);

        return Result.Created(client.ToResponse(), $"{ClientRoutes.Base}/{client.Id}");
    }
}
