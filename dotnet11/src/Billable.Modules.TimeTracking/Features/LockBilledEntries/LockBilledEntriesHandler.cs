using Billable.Modules.TimeTracking.Infrastructure;
using Billable.Modules.TimeTracking.PublicApi;

namespace Billable.Modules.TimeTracking.Features.LockBilledEntries;

/// <summary>
/// Locks the time entries billed on an invoice, all or none.
/// A slice without an endpoint: its trigger is the <c>ITimeTrackingModuleApi.LockEntriesAsync</c> command,
/// which Invoicing calls before it issues an invoice, so a refusal can still stop the issue.
/// </summary>
internal sealed class LockBilledEntriesHandler(TimeTrackingDbContext db, ILogger<LockBilledEntriesHandler> logger) : IHandler
{
    public async Task<LockEntriesResult> HandleAsync(Guid invoiceId, IReadOnlyCollection<Guid> timeEntryIds, CancellationToken ct)
    {
        var entries = await db.TimeEntries
            .Where(e => timeEntryIds.Contains(e.Id))
            .ToListAsync(ct);

        // An entry may have been deleted since the draft was made.
        var cannotBeBilled = timeEntryIds.Except(entries.Select(e => e.Id)).ToList();

        foreach (var entry in entries)
        {
            // Both rejections (TimeEntryLocked, TimeEntryNotBillable) end up in the same public case,
            // which lists the entries; the caller only needs to know which time it cannot bill.
            if (entry.MarkBilled(invoiceId) is not null)
            {
                cannotBeBilled.Add(entry.Id);
            }
        }

        if (cannotBeBilled.Count > 0)
        {
            // All or none: forget the entries already marked, so no later SaveChanges in this scope stores them.
            db.ChangeTracker.Clear();
            return new TimeCannotBeBilled(cannotBeBilled);
        }

        await db.SaveChangesAsync(ct);

        logger.LogInformation("Locked {Count} time entries billed on invoice {InvoiceId}", entries.Count, invoiceId);
        return new Success();
    }
}
