using Billable.Modules.TimeTracking.Features.Shared;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.ListProjects;

internal sealed class ListProjectsEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet(TimeTrackingRoutes.Projects, async (Guid? clientId, TimeTrackingDbContext db, CancellationToken ct) =>
            {
                var query = db.Projects.AsNoTracking();
                if (clientId is not null)
                {
                    query = query.Where(p => p.ClientId == clientId);
                }

                return Results.Ok(await query
                    .OrderBy(p => p.Name)
                    .Select(ProjectMappings.Projection)
                    .ToListAsync(ct));
            })
            .WithName("ListProjects")
            .WithTags(TimeTrackingRoutes.ProjectsTag)
            .Produces<List<ProjectResponse>>();
}
