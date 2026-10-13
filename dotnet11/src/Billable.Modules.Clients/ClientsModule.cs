using Billable.Common;
using Billable.Common.Persistence;
using Billable.Modules.Clients.Infrastructure;
using Billable.Modules.Clients.PublicApi;

namespace Billable.Modules.Clients;

public static class ClientsModule
{
    public const string Schema = "clients";

    public static IHostApplicationBuilder AddClientsModule(this IHostApplicationBuilder builder)
    {
        builder.AddModuleDbContext<ClientsDbContext>(Schema);
        builder.Services.AddModuleFeatures(typeof(ClientsModule).Assembly);
        builder.Services.AddScoped<IClientsModuleApi, ClientsModuleApi>();

        return builder;
    }
}
