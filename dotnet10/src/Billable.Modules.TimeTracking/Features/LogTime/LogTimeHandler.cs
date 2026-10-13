using Billable.Modules.TimeTracking.Domain;
using Billable.Modules.TimeTracking.Features.Shared;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.LogTime;

internal sealed class LogTimeHandler(TimeTrackingDbContext db) : IHandler
{
    public async Task<Result<TimeEntryResponse>> HandleAsync(LogTimeRequest request, CancellationToken ct)
    {
        var project = await db.Projects.FindAsync([request.ProjectId], ct);
        if (project is null)
        {
            return TimeTrackingErrors.ProjectNotFound(request.ProjectId);
        }

        var logged = TimeEntry.Log(project, request.Date, request.Hours, request.Description, request.IsBillable);
        if (!logged.IsSuccess)
        {
            return logged.Map(e => e.ToResponse());
        }

        db.TimeEntries.Add(logged.Value);
        await db.SaveChangesAsync(ct);

        return Result.Created(logged.Value.ToResponse(), $"{TimeTrackingRoutes.TimeEntries}/{logged.Value.Id}");
    }
}
