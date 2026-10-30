using Billable.Modules.TimeTracking.Domain;
using Billable.Modules.TimeTracking.Infrastructure;
using Microsoft.Extensions.Options;

namespace Billable.Modules.TimeTracking.Features.ReserveEntries;

internal sealed class ReservationOptions
{
    public const string SectionName = "TimeTracking:Reservations";

    /// <summary>
    /// How long a reservation waits for its invoice to be issued. Issuing takes milliseconds; the margin covers a
    /// slow request. An expired reservation is released only if the invoice was not issued (see ExpireReservations).
    /// </summary>
    public TimeSpan Duration { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>How often expired reservations are checked.</summary>
    public TimeSpan CheckInterval { get; init; } = TimeSpan.FromMinutes(1);
}

/// <summary>
/// Reserves the time entries of an invoice that is about to be issued, all or none.
/// A slice without an endpoint: its trigger is the <c>ITimeTrackingModuleApi.ReserveEntriesAsync</c> command,
/// which Invoicing calls before it issues an invoice, so a refusal can still stop the issue.
/// </summary>
/// <remarks>
/// The reservation is final only once the invoice is issued (<c>ConfirmBilledEntries</c>, triggered by the
/// <c>InvoiceIssued</c> event). If issuing fails, nobody has to undo anything: the reservation expires.
/// </remarks>
internal sealed class ReserveEntriesHandler(
    TimeTrackingDbContext db,
    TimeProvider timeProvider,
    IOptions<ReservationOptions> options,
    ILogger<ReserveEntriesHandler> logger) : IHandler
{
    public async Task<Result> HandleAsync(Guid invoiceId, IReadOnlyCollection<Guid> timeEntryIds, CancellationToken ct)
    {
        var entries = await db.TimeEntries
            .Where(e => timeEntryIds.Contains(e.Id))
            .ToListAsync(ct);

        // An entry may have been deleted since the draft was made.
        var cannotBeBilled = timeEntryIds.Except(entries.Select(e => e.Id)).ToList();
        var until = timeProvider.GetUtcNow() + options.Value.Duration;

        foreach (var entry in entries)
        {
            if (!entry.Reserve(invoiceId, until).IsSuccess)
            {
                cannotBeBilled.Add(entry.Id);
            }
        }

        if (cannotBeBilled.Count > 0)
        {
            // All or none: forget the entries already reserved, so no later SaveChanges in this scope stores them.
            db.ChangeTracker.Clear();
            return TimeTrackingErrors.TimeCannotBeBilled(cannotBeBilled);
        }

        await db.SaveChangesAsync(ct);

        logger.LogInformation("Reserved {Count} time entries for invoice {InvoiceId} until {Until}", entries.Count, invoiceId, until);
        return Result.Success();
    }
}
