using Billable.Modules.TimeTracking.Infrastructure;

namespace Billable.Modules.TimeTracking.Features.ReleaseBilledEntries;

/// <summary>
/// Makes the entries reserved for or billed on a voided invoice billable again. Triggered by the <c>InvoiceVoided</c>
/// event. (Expired reservations of invoices that were never issued are released by <c>ExpireReservations</c>.)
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
