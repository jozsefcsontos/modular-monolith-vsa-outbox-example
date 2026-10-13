using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.PublicApi;

internal sealed class TimeTrackingModuleApi(TimeTrackingDbContext db) : ITimeTrackingModuleApi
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

    public async Task<IReadOnlyList<Guid>> GetBilledElsewhereAsync(
        IReadOnlyCollection<Guid> timeEntryIds, Guid invoiceId, CancellationToken cancellationToken = default) =>
        await db.TimeEntries
            .AsNoTracking()
            .Where(e => timeEntryIds.Contains(e.Id) && e.InvoiceId != null && e.InvoiceId != invoiceId)
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);
}
