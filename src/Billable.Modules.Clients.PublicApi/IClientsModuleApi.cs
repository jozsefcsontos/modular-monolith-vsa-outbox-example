namespace Billable.Modules.Clients.PublicApi;

/// <summary>The only way other modules may read Clients data (synchronous, in-process).</summary>
public interface IClientsModuleApi
{
    Task<bool> ExistsAsync(Guid clientId, CancellationToken cancellationToken = default);

    Task<ClientBillingProfile?> GetBillingProfileAsync(Guid clientId, CancellationToken cancellationToken = default);
}

public sealed record ClientBillingProfile(
    Guid ClientId,
    string Name,
    decimal HourlyRate,
    string Currency,
    int PaymentTermDays,
    bool IsOnHold);
