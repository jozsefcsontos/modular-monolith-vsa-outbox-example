using Billable.Common.Domain;

namespace Billable.Modules.TimeTracking.PublicApi;

public interface ITimeTrackingModuleApi
{
    // Queries

    /// <summary>Billable, not yet invoiced time of a client in a period (inclusive).</summary>
    Task<IReadOnlyList<UnbilledTimeEntry>> GetUnbilledTimeAsync(
        Guid clientId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    // Commands

    /// <summary>
    /// Bills the given time entries on an invoice and locks them: all or none. Idempotent for the same invoice.
    /// </summary>
    Task<LockEntriesResult> LockEntriesAsync(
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

/// <summary>
/// The outcome of <see cref="ITimeTrackingModuleApi.LockEntriesAsync"/>. Its cases are public because
/// callers in other modules switch on them; the module's own errors stay in its <c>Domain</c>.
/// </summary>
public union LockEntriesResult(Success, TimeCannotBeBilled);

/// <summary>Entries that are on another invoice, are not billable or no longer exist. Nothing was locked.</summary>
public sealed record TimeCannotBeBilled(IReadOnlyList<Guid> TimeEntryIds)
    : Error("TimeTracking.TimeCannotBeBilled", $"Time entries are on another invoice, not billable or deleted: {string.Join(", ", TimeEntryIds)}.");
