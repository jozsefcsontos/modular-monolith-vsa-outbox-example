using Billable.Common;
using Billable.Common.Persistence;
using Billable.Modules.Clients;
using Billable.Modules.Invoicing;
using Billable.Modules.Payments;
using Billable.Modules.TimeTracking;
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

// Lets the integration tests start the API with WebApplicationFactory<Program>.
public partial class Program;
