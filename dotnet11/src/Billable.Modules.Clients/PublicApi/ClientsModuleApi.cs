using Billable.Modules.Clients.Infrastructure;
using Billable.Modules.Clients.PublicApi;

namespace Billable.Modules.Clients.PublicApi;

internal sealed class ClientsModuleApi(ClientsDbContext db) : IClientsModuleApi
{
    public Task<bool> ExistsAsync(Guid clientId, CancellationToken cancellationToken = default) =>
        db.Clients.AnyAsync(c => c.Id == clientId, cancellationToken);

    public Task<ClientBillingProfile?> GetBillingProfileAsync(Guid clientId, CancellationToken cancellationToken = default) =>
        db.Clients
            .AsNoTracking()
            .Where(c => c.Id == clientId)
            .Select(c => new ClientBillingProfile(c.Id, c.Name, c.HourlyRate, c.Currency, c.PaymentTermDays, c.IsOnHold))
            .SingleOrDefaultAsync(cancellationToken);
}
