using Billable.Common;
using Billable.Common.Persistence;
using Billable.Modules.Payments.Infrastructure;

namespace Billable.Modules.Payments;

public static class PaymentsModule
{
    public const string Schema = "payments";

    public static IHostApplicationBuilder AddPaymentsModule(this IHostApplicationBuilder builder)
    {
        builder.AddModuleDbContext<PaymentsDbContext>(Schema);
        builder.Services.AddModuleFeatures(typeof(PaymentsModule).Assembly);

        return builder;
    }
}
