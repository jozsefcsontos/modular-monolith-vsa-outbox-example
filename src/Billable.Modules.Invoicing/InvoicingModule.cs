using Billable.Common;
using Billable.Common.Persistence;
using Billable.Modules.Invoicing.Features.ApplyLateFees;
using Billable.Modules.Invoicing.Infrastructure;
using Billable.Modules.Invoicing.PublicApi;

namespace Billable.Modules.Invoicing;

public static class InvoicingModule
{
    public const string Schema = "invoicing";

    public static IHostApplicationBuilder AddInvoicingModule(this IHostApplicationBuilder builder)
    {
        builder.AddModuleDbContext<InvoicingDbContext>(Schema);
        builder.Services.AddModuleFeatures(typeof(InvoicingModule).Assembly);
        builder.Services.AddScoped<IInvoicingModuleApi, InvoicingModuleApi>();

        builder.Services.Configure<LateFeeOptions>(builder.Configuration.GetSection(LateFeeOptions.SectionName));
        builder.Services.AddHostedService<ApplyLateFeesJob>();

        return builder;
    }
}
