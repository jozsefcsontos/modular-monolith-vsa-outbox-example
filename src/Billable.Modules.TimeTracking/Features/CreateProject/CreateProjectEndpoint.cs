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
        app.MapPost(TimeTrackingRoutes.Projects, async (
                CreateProjectRequest request,
                IValidator<CreateProjectRequest> validator,
                CreateProjectHandler handler,
                CancellationToken ct) =>
            {
                var validation = await validator.ValidateRequestAsync(request, ct);
                if (!validation.IsSuccess)
                {
                    return validation.ToMinimalApiResult();
                }

                return (await handler.HandleAsync(request, ct)).ToMinimalApiResult();
            })
            .WithName("CreateProject")
            .WithTags(TimeTrackingRoutes.ProjectsTag)
            .Produces<ProjectResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
}
