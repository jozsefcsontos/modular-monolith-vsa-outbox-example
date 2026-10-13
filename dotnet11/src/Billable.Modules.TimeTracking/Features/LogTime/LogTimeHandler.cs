using Billable.Modules.TimeTracking.Domain;
using Billable.Modules.TimeTracking.Features.Shared;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.LogTime;

internal union LogTimeResult(TimeEntryResponse, ProjectNotFound, ProjectArchived, InvalidHours);

internal sealed class LogTimeHandler(TimeTrackingDbContext db) : IHandler
{
    public async Task<LogTimeResult> HandleAsync(LogTimeRequest request, CancellationToken ct)
    {
        var project = await db.Projects.FindAsync([request.ProjectId], ct);
        if (project is null)
        {
            return new ProjectNotFound(request.ProjectId);
        }

        return TimeEntry.Log(project, request.Date, request.Hours, request.Description, request.IsBillable) switch
        {
            TimeEntry entry => await SaveAsync(entry, ct),
            ProjectArchived archived => archived,
            InvalidHours invalid => invalid,
        };
    }

    private async Task<TimeEntryResponse> SaveAsync(TimeEntry entry, CancellationToken ct)
    {
        db.TimeEntries.Add(entry);
        await db.SaveChangesAsync(ct);
        return entry.ToResponse();
    }
}
