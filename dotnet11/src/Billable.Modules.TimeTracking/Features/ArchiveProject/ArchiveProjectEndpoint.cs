using Billable.Modules.TimeTracking.Domain;
using Billable.Modules.TimeTracking.Features.Shared;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.ArchiveProject;

internal sealed class ArchiveProjectEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost($"{TimeTrackingRoutes.ProjectById}/archive", async Task<IResult> (Guid projectId, ArchiveProjectHandler handler, CancellationToken ct) =>
                await handler.HandleAsync(projectId, ct) switch
                {
                    Success => TypedResults.NoContent(),
                    ProjectNotFound error => ApiProblems.NotFound(error),
                    ProjectArchived error => ApiProblems.Conflict(error),
                })
            .WithName("ArchiveProject")
            .WithTags(TimeTrackingRoutes.ProjectsTag)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal union ArchiveProjectResult(Success, ProjectNotFound, ProjectArchived);

internal sealed class ArchiveProjectHandler(TimeTrackingDbContext db) : IHandler
{
    public async Task<ArchiveProjectResult> HandleAsync(Guid projectId, CancellationToken ct)
    {
        var project = await db.Projects.FindAsync([projectId], ct);
        if (project is null)
        {
            return new ProjectNotFound(projectId);
        }

        if (project.Archive() is { } rejected)
        {
            return rejected;
        }

        await db.SaveChangesAsync(ct);
        return new Success();
    }
}
