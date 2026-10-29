using Billable.Modules.TimeTracking.Features.ReserveEntries;
using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.PublicApi;

/// <remarks>Queries are answered here; commands delegate to their slice's handler.</remarks>
internal sealed class TimeTrackingModuleApi(
    TimeTrackingDbContext db,
    ReserveEntriesHandler reserveEntries) : ITimeTrackingModuleApi
{
    public async Task<IReadOnlyList<UnbilledTimeEntry>> GetUnbilledTimeAsync(
        Guid clientId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default) =>
        await db.TimeEntries
            .AsNoTracking()
            .Where(e => e.ClientId == clientId && e.IsBillable && e.InvoiceId == null && e.Date >= from && e.Date <= to)
            .Join(db.Projects, e => e.ProjectId, p => p.Id, (e, p) => new { Entry = e, ProjectName = p.Name })
            .OrderBy(x => x.Entry.Date)
            .Select(x => new UnbilledTimeEntry(x.Entry.Id, x.ProjectName, x.Entry.Date, x.Entry.Hours, x.Entry.Description))
            .ToListAsync(cancellationToken);

    public Task<Result> ReserveEntriesAsync(
        Guid invoiceId, IReadOnlyCollection<Guid> timeEntryIds, CancellationToken cancellationToken = default) =>
        reserveEntries.HandleAsync(invoiceId, timeEntryIds, cancellationToken);
}
