using Billable.Modules.TimeTracking.Domain;
using Billable.Modules.TimeTracking.Features.Shared;

namespace Billable.Modules.TimeTracking.Features.CreateProject;

internal sealed record CreateProjectRequest(Guid ClientId, string Name);

internal sealed class CreateProjectValidator : AbstractValidator<CreateProjectRequest>
{
    public CreateProjectValidator()
    {
        RuleFor(x => x.ClientId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
    }
}

internal sealed class CreateProjectEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost(TimeTrackingRoutes.Projects, async Task<IResult> (
                CreateProjectRequest request,
                IValidator<CreateProjectRequest> validator,
                CreateProjectHandler handler,
                CancellationToken ct) =>
            {
                if (await validator.ValidateRequestAsync(request, ct) is { } invalid)
                {
                    return invalid;
                }

                var result = await handler.HandleAsync(request, ct);
                return result switch
                {
                    ProjectResponse project => TypedResults.Created($"{TimeTrackingRoutes.Projects}/{project.Id}", project),
                    ClientNotFound error => ApiProblems.NotFound(error),
                };
            })
            .WithName("CreateProject")
            .WithTags(TimeTrackingRoutes.ProjectsTag)
            .Produces<ProjectResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
