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
        app.MapPut(TimeTrackingRoutes.TimeEntryById, async (
                Guid timeEntryId,
                ChangeTimeEntryRequest request,
                IValidator<ChangeTimeEntryRequest> validator,
                ChangeTimeEntryHandler handler,
                CancellationToken ct) =>
            {
                var validation = await validator.ValidateRequestAsync(request, ct);
                if (!validation.IsSuccess)
                {
                    return validation.ToMinimalApiResult();
                }

                return (await handler.HandleAsync(timeEntryId, request, ct)).ToMinimalApiResult();
            })
            .WithName("ChangeTimeEntry")
            .WithTags(TimeTrackingRoutes.TimeEntriesTag)
            .Produces<TimeEntryResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal sealed class ChangeTimeEntryHandler(TimeTrackingDbContext db) : IHandler
{
    public async Task<Result<TimeEntryResponse>> HandleAsync(Guid timeEntryId, ChangeTimeEntryRequest request, CancellationToken ct)
    {
        var entry = await db.TimeEntries.FindAsync([timeEntryId], ct);
        if (entry is null)
        {
            return TimeTrackingErrors.EntryNotFound(timeEntryId);
        }

        var result = entry.Change(request.Date, request.Hours, request.Description, request.IsBillable);
        if (!result.IsSuccess)
        {
            return result;
        }

        await db.SaveChangesAsync(ct);
        return entry.ToResponse();
    }
}
