using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.ReleaseBilledEntries;

/// <summary>
/// Makes the entries billed on an invoice billable again. Two triggers: the <c>InvoiceVoided</c> event,
/// and the <c>ITimeTrackingModuleApi.ReleaseEntriesAsync</c> command (Invoicing undoing a lock when issuing fails).
/// </summary>
internal sealed class ReleaseBilledEntriesHandler(TimeTrackingDbContext db, ILogger<ReleaseBilledEntriesHandler> logger) : IHandler
{
    public async Task HandleAsync(Guid invoiceId, CancellationToken ct)
    {
        var entries = await db.TimeEntries
            .Where(e => e.InvoiceId == invoiceId)
            .ToListAsync(ct);

        foreach (var entry in entries)
        {
            entry.ReleaseFrom(invoiceId);
        }

        await db.SaveChangesAsync(ct);

        logger.LogInformation("Released {Count} time entries of invoice {InvoiceId}", entries.Count, invoiceId);
    }
}
