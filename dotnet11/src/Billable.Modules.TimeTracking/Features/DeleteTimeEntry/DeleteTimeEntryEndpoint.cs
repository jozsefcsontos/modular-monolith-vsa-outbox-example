using Billable.Modules.TimeTracking.Domain;
using Billable.Modules.TimeTracking.Features.Shared;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.DeleteTimeEntry;

internal sealed class DeleteTimeEntryEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete(TimeTrackingRoutes.TimeEntryById, async Task<IResult> (Guid timeEntryId, DeleteTimeEntryHandler handler, CancellationToken ct) =>
                await handler.HandleAsync(timeEntryId, ct) switch
                {
                    Success => TypedResults.NoContent(),
                    TimeEntryNotFound error => ApiProblems.NotFound(error),
                    TimeEntryLocked error => ApiProblems.Conflict(error),
                })
            .WithName("DeleteTimeEntry")
            .WithTags(TimeTrackingRoutes.TimeEntriesTag)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal union DeleteTimeEntryResult(Success, TimeEntryNotFound, TimeEntryLocked);

internal sealed class DeleteTimeEntryHandler(TimeTrackingDbContext db) : IHandler
{
    public async Task<DeleteTimeEntryResult> HandleAsync(Guid timeEntryId, CancellationToken ct)
    {
        var entry = await db.TimeEntries.FindAsync([timeEntryId], ct);
        if (entry is null)
        {
            return new TimeEntryNotFound(timeEntryId);
        }

        if (entry.EnsureCanBeDeleted() is { } locked)
        {
            return locked;
        }

        db.TimeEntries.Remove(entry);
        await db.SaveChangesAsync(ct);
        return new Success();
    }
}
