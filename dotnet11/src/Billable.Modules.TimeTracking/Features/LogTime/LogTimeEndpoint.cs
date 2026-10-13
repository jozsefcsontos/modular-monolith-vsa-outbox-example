using Billable.Modules.TimeTracking.Domain;
using Billable.Modules.TimeTracking.Features.Shared;

namespace Billable.Modules.TimeTracking.Features.LogTime;

internal sealed record LogTimeRequest(Guid ProjectId, DateOnly Date, decimal Hours, string Description, bool IsBillable = true);

internal sealed class LogTimeValidator : AbstractValidator<LogTimeRequest>
{
    public LogTimeValidator()
    {
        RuleFor(x => x.ProjectId).NotEmpty();
        RuleFor(x => x.Hours).GreaterThan(0).LessThanOrEqualTo(24);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(1000);
    }
}

internal sealed class LogTimeEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost(TimeTrackingRoutes.TimeEntries, async Task<IResult> (
                LogTimeRequest request,
                IValidator<LogTimeRequest> validator,
                LogTimeHandler handler,
                CancellationToken ct) =>
            {
                if (await validator.ValidateRequestAsync(request, ct) is { } invalid)
                {
                    return invalid;
                }

                var result = await handler.HandleAsync(request, ct);
                return result switch
                {
                    TimeEntryResponse entry => TypedResults.Created($"{TimeTrackingRoutes.TimeEntries}/{entry.Id}", entry),
                    ProjectNotFound error => ApiProblems.NotFound(error),
                    ProjectArchived error => ApiProblems.Conflict(error),
                    InvalidHours error => ApiProblems.BadRequest(error),
                };
            })
            .WithName("LogTime")
            .WithTags(TimeTrackingRoutes.TimeEntriesTag)
            .Produces<TimeEntryResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
