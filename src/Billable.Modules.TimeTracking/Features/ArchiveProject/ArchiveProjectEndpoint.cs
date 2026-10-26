using Billable.Modules.TimeTracking.Domain;
using Billable.Modules.TimeTracking.Features.Shared;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.ArchiveProject;

internal sealed class ArchiveProjectEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost($"{TimeTrackingRoutes.ProjectById}/archive", async (Guid projectId, ArchiveProjectHandler handler, CancellationToken ct) =>
                (await handler.HandleAsync(projectId, ct)).ToMinimalApiResult())
            .WithName("ArchiveProject")
            .WithTags(TimeTrackingRoutes.ProjectsTag)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal sealed class ArchiveProjectHandler(TimeTrackingDbContext db) : IHandler
{
    public async Task<Result> HandleAsync(Guid projectId, CancellationToken ct)
    {
        var project = await db.Projects.FindAsync([projectId], ct);
        if (project is null)
        {
            return TimeTrackingErrors.ProjectNotFound(projectId);
        }

        var result = project.Archive();
        if (!result.IsSuccess)
        {
            return result;
        }

        await db.SaveChangesAsync(ct);
        return Result.NoContent();
    }
}
