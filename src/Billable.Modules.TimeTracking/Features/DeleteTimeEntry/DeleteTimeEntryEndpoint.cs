using Billable.Modules.TimeTracking.Domain;
using Billable.Modules.TimeTracking.Features.Shared;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.DeleteTimeEntry;

internal sealed class DeleteTimeEntryEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete(TimeTrackingRoutes.TimeEntryById, async (Guid timeEntryId, DeleteTimeEntryHandler handler, CancellationToken ct) =>
                (await handler.HandleAsync(timeEntryId, ct)).ToMinimalApiResult())
            .WithName("DeleteTimeEntry")
            .WithTags(TimeTrackingRoutes.TimeEntriesTag)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}

internal sealed class DeleteTimeEntryHandler(TimeTrackingDbContext db) : IHandler
{
    public async Task<Result> HandleAsync(Guid timeEntryId, CancellationToken ct)
    {
        var entry = await db.TimeEntries.FindAsync([timeEntryId], ct);
        if (entry is null)
        {
            return TimeTrackingErrors.EntryNotFound(timeEntryId);
        }

        var result = entry.EnsureCanBeDeleted();
        if (!result.IsSuccess)
        {
            return result;
        }

        db.TimeEntries.Remove(entry);
        await db.SaveChangesAsync(ct);
        return Result.NoContent();
    }
}
