using Billable.Modules.TimeTracking.Domain;
using Billable.Modules.TimeTracking.Features.Shared;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.ChangeTimeEntry;

internal sealed record ChangeTimeEntryRequest(DateOnly Date, decimal Hours, string Description, bool IsBillable);

internal sealed class ChangeTimeEntryValidator : AbstractValidator<ChangeTimeEntryRequest>
{
    public ChangeTimeEntryValidator()
    {
        RuleFor(x => x.Hours).GreaterThan(0).LessThanOrEqualTo(24);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(1000);
    }
}

internal sealed class ChangeTimeEntryEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut(TimeTrackingRoutes.TimeEntryById, async Task<IResult> (
                Guid timeEntryId,
                ChangeTimeEntryRequest request,
                IValidator<ChangeTimeEntryRequest> validator,
                ChangeTimeEntryHandler handler,
                CancellationToken ct) =>
            {
                if (await validator.ValidateRequestAsync(request, ct) is { } invalid)
                {
                    return invalid;
                }

                var result = await handler.HandleAsync(timeEntryId, request, ct);
                return result switch
                {
                    TimeEntryResponse entry => TypedResults.Ok(entry),
                    TimeEntryNotFound error => ApiProblems.NotFound(error),
                    TimeEntryLocked error => ApiProblems.Conflict(error),
                    InvalidHours error => ApiProblems.BadRequest(error),
                };
            })
            .WithName("ChangeTimeEntry")
            .WithTags(TimeTrackingRoutes.TimeEntriesTag)
            .Produces<TimeEntryResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal union ChangeTimeEntryResult(TimeEntryResponse, TimeEntryNotFound, TimeEntryLocked, InvalidHours);

internal sealed class ChangeTimeEntryHandler(TimeTrackingDbContext db) : IHandler
{
    public async Task<ChangeTimeEntryResult> HandleAsync(Guid timeEntryId, ChangeTimeEntryRequest request, CancellationToken ct)
    {
        var entry = await db.TimeEntries.FindAsync([timeEntryId], ct);
        if (entry is null)
        {
            return new TimeEntryNotFound(timeEntryId);
        }

        // The domain union is narrower than the handler's, so each case is passed on explicitly.
        // Add a case to ChangeTimeEntryRejection and this switch stops compiling until it is handled.
        if (entry.Change(request.Date, request.Hours, request.Description, request.IsBillable) is { } rejected)
        {
            return rejected switch
            {
                TimeEntryLocked locked => locked,
                InvalidHours invalid => invalid,
            };
        }

        await db.SaveChangesAsync(ct);
        return entry.ToResponse();
    }
}
