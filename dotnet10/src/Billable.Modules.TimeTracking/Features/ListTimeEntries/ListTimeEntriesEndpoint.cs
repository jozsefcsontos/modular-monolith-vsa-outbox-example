using Billable.Modules.TimeTracking.Features.Shared;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.ListTimeEntries;

internal sealed record ListTimeEntriesQuery(Guid? ClientId, Guid? ProjectId, DateOnly? From, DateOnly? To, bool UnbilledOnly = false);

internal sealed class ListTimeEntriesEndpoint : IApiEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet(TimeTrackingRoutes.TimeEntries, async ([AsParameters] ListTimeEntriesQuery query, ListTimeEntriesHandler handler, CancellationToken ct) =>
                Results.Ok(await handler.HandleAsync(query, ct)))
            .WithName("ListTimeEntries")
            .WithTags(TimeTrackingRoutes.TimeEntriesTag)
            .Produces<List<TimeEntryResponse>>();
}

internal sealed class ListTimeEntriesHandler(TimeTrackingDbContext db) : IHandler
{
    public async Task<List<TimeEntryResponse>> HandleAsync(ListTimeEntriesQuery q, CancellationToken ct)
    {
        var entries = db.TimeEntries.AsNoTracking();

        if (q.ClientId is not null)
        {
            entries = entries.Where(e => e.ClientId == q.ClientId);
        }

        if (q.ProjectId is not null)
        {
            entries = entries.Where(e => e.ProjectId == q.ProjectId);
        }

        if (q.From is not null)
        {
            entries = entries.Where(e => e.Date >= q.From);
        }

        if (q.To is not null)
        {
            entries = entries.Where(e => e.Date <= q.To);
        }

        if (q.UnbilledOnly)
        {
            entries = entries.Where(e => e.InvoiceId == null);
        }

        return await entries
            .OrderBy(e => e.Date)
            .Select(TimeEntryMappings.Projection)
            .ToListAsync(ct);
    }
}
