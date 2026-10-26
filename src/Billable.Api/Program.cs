using Billable.Common;
using Billable.Common.Events;
using Billable.Common.Persistence;
using Billable.Modules.Clients;
using Billable.Modules.Clients.PublicApi;
using Billable.Modules.Invoicing;
using Billable.Modules.Invoicing.PublicApi;
using Billable.Modules.Payments;
using Billable.Modules.Payments.PublicApi;
using Billable.Modules.TimeTracking;
using Billable.Modules.TimeTracking.PublicApi;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<UnhandledExceptionHandler>();
builder.Services.AddSingleton(TimeProvider.System);

builder
    .AddClientsModule()
    .AddTimeTrackingModule()
    .AddInvoicingModule()
    .AddPaymentsModule();

// Domain + integration events only. Every module and PublicApi assembly that defines or handles events.
builder.Services.AddEventBus(
    typeof(ClientsModule).Assembly, typeof(IClientsModuleApi).Assembly,
    typeof(TimeTrackingModule).Assembly, typeof(ITimeTrackingModuleApi).Assembly,
    typeof(InvoicingModule).Assembly, typeof(IInvoicingModuleApi).Assembly,
    typeof(PaymentsModule).Assembly, typeof(PaymentReceivedIntegrationEvent).Assembly);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
    await app.ApplyModuleMigrationsAsync();
}

app.MapDefaultEndpoints();
app.MapApiEndpoints();

app.Run();
