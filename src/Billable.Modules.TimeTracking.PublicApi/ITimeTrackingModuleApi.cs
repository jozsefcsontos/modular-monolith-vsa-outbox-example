using Ardalis.Result;

namespace Billable.Modules.TimeTracking.PublicApi;

public interface ITimeTrackingModuleApi
{
    // Queries

    /// <summary>Billable, not yet invoiced time of a client in a period (inclusive).</summary>
    Task<IReadOnlyList<UnbilledTimeEntry>> GetUnbilledTimeAsync(
        Guid clientId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    // Commands

    /// <summary>
    /// Bills the given time entries on an invoice and locks them: all or none.
    /// Idempotent for the same invoice. Returns a <c>Conflict</c> (code <c>TimeTracking.TimeCannotBeBilled</c>)
    /// listing every entry that is on another invoice, is not billable or no longer exists; nothing is locked then.
    /// </summary>
    Task<Result> LockEntriesAsync(
        Guid invoiceId, IReadOnlyCollection<Guid> timeEntryIds, CancellationToken cancellationToken = default);

    /// <summary>Releases every entry billed on the invoice. Cannot fail; used to undo <see cref="LockEntriesAsync"/>.</summary>
    Task ReleaseEntriesAsync(Guid invoiceId, CancellationToken cancellationToken = default);
}

public sealed record UnbilledTimeEntry(
    Guid TimeEntryId,
    string ProjectName,
    DateOnly Date,
    decimal Hours,
    string Description);
