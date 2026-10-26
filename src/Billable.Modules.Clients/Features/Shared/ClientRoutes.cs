using System.Linq.Expressions;
using Billable.Modules.Clients.Domain;

namespace Billable.Modules.Clients.Features.Shared;

internal static class ClientRoutes
{
    public const string Tag = "Clients";
    public const string Base = "/clients";
    public const string ById = "/clients/{clientId:guid}";
}

internal sealed record ClientResponse(
    Guid Id,
    string Name,
    string Email,
    decimal HourlyRate,
    string Currency,
    int PaymentTermDays,
    bool IsOnHold,
    string? HoldReason);

internal static class ClientMappings
{
    /// <summary>
    /// The only place the Client field list is written. Read slices use it in SQL
    /// (<c>.Select(ClientMappings.Projection)</c>); <c>ToResponse()</c> runs the same expression in memory.
    /// </summary>
    public static readonly Expression<Func<Client, ClientResponse>> Projection =
        c => new ClientResponse(c.Id, c.Name, c.Email, c.HourlyRate, c.Currency, c.PaymentTermDays, c.IsOnHold, c.HoldReason);

    private static readonly Func<Client, ClientResponse> Map = Projection.Compile();

    public static ClientResponse ToResponse(this Client c) => Map(c);
}
