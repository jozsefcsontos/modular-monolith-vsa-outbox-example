using Billable.Common;
using Billable.Common.Persistence;
using Billable.Modules.TimeTracking.Features.ExpireReservations;
using Billable.Modules.TimeTracking.Features.ReserveEntries;
using Billable.Modules.TimeTracking.Infrastructure;
using Billable.Modules.TimeTracking.PublicApi;

namespace Billable.Modules.TimeTracking;

public static class TimeTrackingModule
{
    public const string Schema = "time_tracking";

    public static IHostApplicationBuilder AddTimeTrackingModule(this IHostApplicationBuilder builder)
    {
        builder.AddModuleDbContext<TimeTrackingDbContext>(Schema);
        builder.Services.AddModuleFeatures(typeof(TimeTrackingModule).Assembly);
        builder.Services.AddScoped<ITimeTrackingModuleApi, TimeTrackingModuleApi>();

        builder.Services.Configure<ReservationOptions>(builder.Configuration.GetSection(ReservationOptions.SectionName));
        builder.Services.AddHostedService<ExpireReservationsJob>();

        return builder;
    }
}
