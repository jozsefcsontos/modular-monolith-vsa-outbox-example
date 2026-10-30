using System.Reflection;
using Billable.Modules.Clients;
using Billable.Modules.Clients.PublicApi;
using Billable.Modules.Invoicing;
using Billable.Modules.Invoicing.PublicApi;
using Billable.Modules.Payments;
using Billable.Modules.Payments.PublicApi;
using Billable.Modules.TimeTracking;
using Billable.Modules.TimeTracking.PublicApi;

namespace Billable.ArchitectureTests;

/// <summary>Every module as a pair of assemblies. Add a new module here and every rule covers it.</summary>
public sealed record Module(string Name, Assembly Implementation, Assembly PublicApi)
{
    public static readonly IReadOnlyList<Module> All =
    [
        new("Clients", typeof(ClientsModule).Assembly, typeof(IClientsModuleApi).Assembly),
        new("TimeTracking", typeof(TimeTrackingModule).Assembly, typeof(ITimeTrackingModuleApi).Assembly),
        new("Invoicing", typeof(InvoicingModule).Assembly, typeof(IInvoicingModuleApi).Assembly),
        new("Payments", typeof(PaymentsModule).Assembly, typeof(PaymentReceivedIntegrationEvent).Assembly),
    ];

    public static TheoryData<string> Names => [.. All.Select(m => m.Name)];

    public static Module Named(string name) => All.Single(m => m.Name == name);

    public IEnumerable<Type> Types => Implementation.GetTypes();
}
