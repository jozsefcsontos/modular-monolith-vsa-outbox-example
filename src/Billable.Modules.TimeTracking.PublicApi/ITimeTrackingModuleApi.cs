using Ardalis.Result;

namespace Billable.Modules.TimeTracking.PublicApi;

public interface ITimeTrackingModuleApi
{
    // Queries

    /// <summary>Billable time of a client in a period (inclusive) that is not reserved for or billed on an invoice.</summary>
    Task<IReadOnlyList<UnbilledTimeEntry>> GetUnbilledTimeAsync(
        Guid clientId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    // Commands

    /// <summary>
    /// Reserves the given time entries for an invoice that is about to be issued: all or none. Idempotent for the same
    /// invoice. Returns a <c>Conflict</c> (code <c>TimeTracking.TimeCannotBeBilled</c>) listing every entry that is on
    /// another invoice, is not billable or no longer exists; nothing is reserved then.
    /// </summary>
    /// <remarks>
    /// The reservation becomes final when the invoice's <c>InvoiceIssued</c> event arrives. If the invoice is never
    /// issued, the reservation expires and the time is released: the caller has nothing to undo.
    /// </remarks>
    Task<Result> ReserveEntriesAsync(
        Guid invoiceId, IReadOnlyCollection<Guid> timeEntryIds, CancellationToken cancellationToken = default);
}

public sealed record UnbilledTimeEntry(
    Guid TimeEntryId,
    string ProjectName,
    DateOnly Date,
    decimal Hours,
    string Description);
