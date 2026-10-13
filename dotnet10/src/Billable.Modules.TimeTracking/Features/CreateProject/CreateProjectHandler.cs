using Billable.Modules.Clients.PublicApi;
using Billable.Modules.TimeTracking.Domain;
using Billable.Modules.TimeTracking.Features.Shared;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.CreateProject;

/// <summary>Uses the Clients public API: modules never touch each other's tables.</summary>
internal sealed class CreateProjectHandler(TimeTrackingDbContext db, IClientsModuleApi clients) : IHandler
{
    public async Task<Result<ProjectResponse>> HandleAsync(CreateProjectRequest request, CancellationToken ct)
    {
        if (!await clients.ExistsAsync(request.ClientId, ct))
        {
            return TimeTrackingErrors.ClientNotFound(request.ClientId);
        }

        var project = Project.Create(request.ClientId, request.Name);
        db.Projects.Add(project);
        await db.SaveChangesAsync(ct);

        return Result.Created(project.ToResponse(), $"{TimeTrackingRoutes.Projects}/{project.Id}");
    }
}
